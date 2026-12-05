using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;
using VectorLogistics.Core;

namespace VectorLogistics.Runtime
{
    [DefaultExecutionOrder(150)]
    public sealed class AudioPresenter : MonoBehaviour
    {
        private static readonly Unity.Profiling.ProfilerMarker MixMarker =
            new Unity.Profiling.ProfilerMarker("Gameplay audio mix");
        private enum Score { Menu, Work, Tension, Critical, Result }
        private sealed class Voice
        {
            public AudioSource Source;
            public SfxClipSet Cue;
            public long Entity;
            public Vector3 Position;
            public float Gain, Target, Fade, Started;
            public int TrackedFrame;
        }

        internal struct LoopCandidate
        {
            public SfxId Id;
            public long Entity;
            public Vector3 Position;
            public float Gain;
        }

        private const float MusicHeadroom = .3981f;
        private const float MusicFade = .8f;
        private const int WorldOneShotStart = 6, WorldOneShotEnd = 16;
        private const int WildlifeVoiceLimit = 2;
        private readonly AudioSource[] music = new AudioSource[2];
        private readonly Voice[] voices = new Voice[28];
        private readonly Dictionary<SfxId, SfxClipSet> catalog = new Dictionary<SfxId, SfxClipSet>();
        private readonly Dictionary<(SfxId, long), (float time, int index)> recent =
            new Dictionary<(SfxId, long), (float, int)>();
        private readonly Queue<(SfxId id, long entity, float at)> alerts = new Queue<(SfxId, long, float)>(4);
        private readonly Dictionary<(SfxId, int, int), float> localGroups =
            new Dictionary<(SfxId, int, int), float>();
        private readonly List<LoopCandidate> nearest = new List<LoopCandidate>(9);
        private readonly System.Random random = new System.Random();
        private readonly System.Random wildlifeRandom = new System.Random(8079);
        private AudioClip[] score;
        private AudioMixer mixer;
        private Score? current, pending;
        private int active, musicPercent, sfxPercent;
        private int appliedMusic=-1, appliedSfx=-1;
        private bool musicInMixer, sfxInMixer;
        private float blend = 1, duck, duckUntil, zoom = 1, nextUi;
        private Vector3 listenerPosition, listenerRight = Vector3.right;
        private GameObject listenerAnchor;
        private bool suspended, ready;
        private bool quietInBackground, systemSuspended;
        private float backgroundGain=1;
        private int gestureDepth, gestureRank;
        private bool gestureConsumed;
        private SfxId gestureCue;
        private float gesturePitch;
#if UNITY_EDITOR || VL_INTERNAL_BUILD
        private System.IO.StreamWriter audit;
        private long auditTick;
        private int auditSession;
#endif

        public int VoiceCount => voices.Length;
        public int CatalogCount => catalog.Count;
        public int PlayedCount { get; private set; }
        public SfxId LastPlayed { get; private set; }

        public void Initialize(M0Content content, HostSettings settings)
        {
            foreach (var entry in content.GameplaySfx)
                if (entry != null && entry.Clips.Length > 0) catalog.Add(entry.Id, entry);

            score = new[] { Resources.Load<AudioClip>("M6Audio/Menu"), content.ReviewAudio[6],
                Resources.Load<AudioClip>("M6Audio/Tension"), Resources.Load<AudioClip>("M6Audio/Critical"),
                Resources.Load<AudioClip>("M6Audio/Result") };
            mixer=content.Mixer;
            for (int i = 0; i < music.Length; i++) music[i] = Source("Music", true, content.Mixer);
            for (int i = 0; i < voices.Length; i++)
            {
                string group = i < 3 ? "UI" : i < 6 ? "Alert" : i < 24 ? "World" : "Ambience";
                var source = Source(group, false, content.Mixer);
                source.priority = i < 6 ? 32 : i < 24 ? 96 : 128;
                voices[i] = new Voice { Source = source };
            }
            ready = true;
            OpenAudit();
            Apply(settings);
            SetContext(true, Outcome.Running, null);
        }

        private AudioSource Source(string group, bool loop, AudioMixer mixer)
        {
            var source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = loop;
            source.dopplerLevel = 0;
            source.spatialBlend = 0;
            if (mixer != null)
            {
                var groups = mixer.FindMatchingGroups(group);
                if (groups.Length == 1) source.outputAudioMixerGroup = groups[0];
            }
            return source;
        }

        public void BindListener(Camera camera)
        {
            var old = camera.GetComponent<AudioListener>();
            if (old != null) old.enabled = false;
            UnityEngine.Object.FindFirstObjectByType<StartupSplash>()?.ReleaseListener();
            listenerAnchor = new GameObject("Audio focus", typeof(AudioListener));
            listenerAnchor.transform.SetParent(transform, false);
#if UNITY_EDITOR || VL_INTERNAL_BUILD
            SfxMixCapture.Attach(listenerAnchor);
#endif
        }

        public void SetListener(WorldView world, CameraController camera)
        {
            Vector3 point = camera.Target;
            point.y = world.GroundHeight(point) + 6;
            listenerPosition = point;
            var rotation = Quaternion.Euler(0, camera.Yaw, 0);
            listenerRight = rotation * Vector3.right;
            if (listenerAnchor != null) listenerAnchor.transform.SetPositionAndRotation(point, rotation);
            zoom = Mathf.Lerp(1, .25f, Mathf.InverseLerp(90, 150, camera.Distance));
        }

        public void SetContext(bool menu, Outcome outcome, EventState events)
        {
            var next = outcome != Outcome.Running ? Score.Result : menu ? Score.Menu : GameplayScore(events);
            if (current == next) { pending = null; return; }
            if (blend < 1) { pending = next; return; }
            ChangeScore(next);
        }

        private static Score GameplayScore(EventState events)
        {
            if (events == null) return Score.Work;
            long? firstActiveId = null;
            foreach (var item in EventRules.Records(events))
            {
                if (!EventRules.Active(item)) continue;
                if (firstActiveId.HasValue && firstActiveId.Value != item.Id) return Score.Critical;
                firstActiveId = item.Id;
            }
            return firstActiveId.HasValue ? Score.Tension : Score.Work;
        }

        private void ChangeScore(Score next)
        {
            bool first = !current.HasValue;
            current = next;
            active = 1 - active;
            var target = music[active];
            target.clip = score[(int)next] ?? score[(int)Score.Work];
            blend = first ? 1 : 0;
            if (target.clip != null) target.Play();
        }

        public static float SliderGain(int percent)
        {
            float linear = Mathf.Clamp01(percent / 100f);
            return linear * linear;
        }

        public static float SliderDb(int percent) =>
            percent==0?-80:Mathf.Max(-80,20*Mathf.Log10(SliderGain(percent)));

        public void Apply(HostSettings settings)
        {
            musicPercent = settings.Music;
            sfxPercent = settings.Sfx;
            if (sfxPercent == 0 && ready)
            {
                foreach (var voice in voices) Stop(voice);
                alerts.Clear();
            }
        }

        public void Suspend(bool value)
        {
            if (suspended == value || !ready) return;
            suspended = value;
            if (!value) return;
            foreach (var voice in voices) Stop(voice);
            alerts.Clear();
        }

        internal void SetBackgroundMusic(bool quiet,bool systemPaused)
        {
            quietInBackground=quiet;
            systemSuspended=systemPaused;
        }

        public void Gesture(Action action)
        {
            if (gestureDepth++ == 0)
            {
                gestureCue = SfxId.ui_select;
                gesturePitch = 1;
                gestureRank = 0;
                gestureConsumed = false;
            }
            try { action?.Invoke(); }
            finally
            {
                if (--gestureDepth == 0 && !gestureConsumed)
                    Play(gestureCue, pitch: gesturePitch);
            }
        }

        public bool InGesture => gestureDepth > 0;

        public void ClaimGesture()
        {
            if (InGesture) gestureConsumed = true;
        }

        public void Feedback(SfxId id, int rank = 2, float pitch = 1)
        {
            if (!InGesture)
            {
                Play(id, pitch: pitch);
                return;
            }
            if (rank < gestureRank) return;
            gestureRank = rank;
            gestureCue = id;
            gesturePitch = pitch;
        }

        public void Play(SfxId id, long entity = 0, Vector3 position = default, float pitch = 1, float strength = 1)
        {
            if (!ready || SfxClipSet.IsWildlife(id) || !catalog.TryGetValue(id, out var cue) || cue.Loop) return;
            if (suspended || sfxPercent == 0) { Record(id,entity,"muted"); return; }
            float now = Time.unscaledTime;
            bool important = cue.Priority >= 4;
            if (cue.Bus == SfxBus.World && SpatialGain(cue, position) <= .001f)
            { Record(id,entity,"out-of-range"); return; }
            if (cue.Bus == SfxBus.UI && id == SfxId.ui_select && now < nextUi) return;
            var key = (id, entity);
            if (!important && recent.TryGetValue(key, out var prior) && now - prior.time < cue.Repeat) return;
            if (id is SfxId.build_start or SfxId.build_frame or SfxId.build_complete or SfxId.build_remove
                or SfxId.cargo_load or SfxId.cargo_unload or SfxId.cargo_bulk or SfxId.freight_lift
                or SfxId.people_candidate or SfxId.people_settle or SfxId.alert_warning or SfxId.order_arrival)
            {
                var zone = (id, Mathf.FloorToInt(position.x / 16), Mathf.FloorToInt(position.z / 16));
                float window=id==SfxId.order_arrival?.35f:.15f;
                if (localGroups.TryGetValue(zone,out float start) && now < start + window)
                { Record(id,entity,"aggregated"); return; }
                if (localGroups.Count >= 512) localGroups.Clear();
                localGroups[zone] = now;
            }
            if (cue.Bus == SfxBus.UI && id == SfxId.ui_select) nextUi = now + .1f;
            var voice = FindVoice(cue);
            if (voice == null)
            {
                if (cue.Priority == 4 && alerts.Count < 4) alerts.Enqueue((id, entity, now));
                Record(id,entity,"voice-limit");
                return;
            }
            if (important) duckUntil = Mathf.Max(duckUntil, now + .55f);
            StartVoice(voice, cue, entity, position, pitch, strength);
        }

        private Voice FindVoice(SfxClipSet cue)
        {
            var range = cue.Bus switch
            {
                SfxBus.UI => (0, 3),
                SfxBus.Alert => cue.Priority == 5 ? (3, 4) : (4, 6),
                SfxBus.World => cue.Loop ? (WorldOneShotEnd, 24) : (WorldOneShotStart, WorldOneShotEnd),
                _ => (24, 28)
            };
            Voice weakest = null;
            for (int i = range.Item1; i < range.Item2; i++)
            {
                var voice = voices[i];
                if (voice.Cue == null || !voice.Source.isPlaying) return voice;
                if (weakest == null || voice.Cue.Priority < weakest.Cue.Priority ||
                    voice.Cue.Priority == weakest.Cue.Priority && voice.Started < weakest.Started) weakest = voice;
            }
            if (cue.Loop || cue.Priority == 4 && weakest.Cue.Priority >= 4 ||
                weakest.Cue.Priority > cue.Priority) return null;
            return weakest;
        }

        internal bool PlayWildlife(SfxId id, long entity, Vector3 position, string marker)
        {
            if (!ready || !SfxClipSet.IsWildlife(id) || !catalog.TryGetValue(id, out var cue)) return false;
            if (suspended || sfxPercent == 0) { Record(id, entity, "muted", position: position, marker: marker); return false; }
            if (SpatialGain(cue, position) <= .001f)
            { Record(id, entity, "out-of-range", position: position, marker: marker); return false; }
            Voice free = null;
            int wildlife = 0;
            for (int i = WorldOneShotStart; i < WorldOneShotEnd; i++)
            {
                var voice = voices[i];
                if (voice.Cue == null || !voice.Source.isPlaying) { free ??= voice; continue; }
                if (!SfxClipSet.IsWildlife(voice.Cue.Id)) continue;
                if (voice.Entity == entity) return false;
                wildlife++;
            }
            if (free == null || wildlife >= WildlifeVoiceLimit)
            { Record(id, entity, "voice-limit", position: position, marker: marker); return false; }
            StartVoice(free, cue, entity, position, 1, WildlifeGain(id), marker);
            return true;
        }

        internal float WildlifeScore(SfxId id, Vector3 position)
        {
            float range = RangeScore(id, position);
            return range > .001f ? range * WildlifeGain(id) : 0;
        }

        private static float WildlifeGain(SfxId id) => id == SfxId.wildlife_crow_call ? .3981f : .2512f;

        internal void TrackWildlife(long entity, Vector3 position)
        {
            for (int i = WorldOneShotStart; i < WorldOneShotEnd; i++)
            {
                var voice = voices[i];
                if (voice.Cue == null || voice.Entity != entity || !SfxClipSet.IsWildlife(voice.Cue.Id)) continue;
                voice.Position = position;
                voice.TrackedFrame = Time.frameCount;
            }
        }

        internal void FadeWildlifeVoices(bool all)
        {
            for (int i = WorldOneShotStart; i < WorldOneShotEnd; i++)
            {
                var voice = voices[i];
                if (voice?.Cue != null && SfxClipSet.IsWildlife(voice.Cue.Id) &&
                    (all || voice.TrackedFrame != Time.frameCount)) FadeWildlife(voice);
            }
        }

        private static void FadeWildlife(Voice voice)
        {
            if (voice.Target == 0) return;
            voice.Fade = voice.Gain / .16f;
            voice.Target = 0;
        }

        private void StartVoice(Voice voice, SfxClipSet cue, long entity, Vector3 position, float pitch, float strength,
            string marker = null)
        {
            var source = voice.Source;
            if (source.isPlaying&&voice.Cue!=null)Record(voice.Cue.Id,voice.Entity,"preempted");
            source.Stop();
            var key = (cue.Id, entity);
            bool wildlife = SfxClipSet.IsWildlife(cue.Id);
            int index = (wildlife ? wildlifeRandom : random).Next(cue.Clips.Length);
            if (cue.Clips.Length > 1 && recent.TryGetValue(key, out var prior) && index == prior.index)
                index = (index + 1) % cue.Clips.Length;
            if (recent.Count >= 8192) recent.Clear();
            float now = Time.unscaledTime;
            recent[key] = (now, index);
            voice.Cue = cue;
            voice.Entity = entity;
            voice.Position = position;
            voice.Started = now;
            voice.TrackedFrame = Time.frameCount;
            voice.Target = strength;
            voice.Gain = cue.Loop ? 0 : strength;
            voice.Fade = cue.Bus == SfxBus.Ambience ? 1.05f : .2f;
            source.clip = cue.Clips[index];
            source.loop = cue.Loop;
            source.pitch = cue.Bus == SfxBus.World && !cue.Loop && !wildlife
                ? pitch * Mathf.Lerp(.96f, 1.04f, (float)random.NextDouble()) : pitch;
            if (cue.Bus == SfxBus.World && !cue.Loop && !wildlife)
                voice.Gain *= Mathf.Lerp(.8414f, 1.1885f, (float)random.NextDouble());
            MixVoice(voice);
            if (cue.Loop) source.time = (float)random.NextDouble() * source.clip.length;
            source.Play();
            Record(cue.Id,entity,"played",source.clip.name,position,marker);
            if (!cue.Loop) { PlayedCount++; LastPlayed = cue.Id; }
        }

        private float SpatialGain(SfxClipSet cue, Vector3 position)
        {
            float distance = Vector2.Distance(new Vector2(listenerPosition.x, listenerPosition.z), new Vector2(position.x, position.z));
            return (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(cue.Near, cue.Far, distance))) * zoom;
        }

        internal float RangeScore(SfxId id, Vector3 position) =>
            catalog.TryGetValue(id, out var cue) ? SpatialGain(cue, position) : 0;

        internal void UpdateWorldLoops(List<LoopCandidate> candidates)
        {
            nearest.Clear();
            if (!suspended && sfxPercent > 0)
                foreach (var candidate in candidates)
                {
                    float score = candidate.Gain;
                    foreach (var voice in voices)
                        if (voice.Cue?.Id == candidate.Id && voice.Entity == candidate.Entity && voice.Source.loop)
                        { score *= 1.413f; break; }

                    var ranked = candidate;
                    ranked.Gain = score;
                    int i = 0;
                    while (i < nearest.Count && nearest[i].Gain >= score) i++;
                    if (i >= 8) continue;
                    nearest.Insert(i, ranked);
                    if (nearest.Count > 8) nearest.RemoveAt(8);
                }
            for (int i = 16; i < 24; i++) voices[i].Target = 0;
            foreach (var candidate in nearest) SetLoop(candidate.Id, candidate.Entity, candidate.Position, 1);
        }

        internal void SetLoop(SfxId id, long entity, Vector3 position, float gain)
        {
            if (!ready || !catalog.TryGetValue(id, out var cue) || !cue.Loop) return;
            int begin = cue.Bus == SfxBus.World ? 16 : 24;
            int end = cue.Bus == SfxBus.World ? 24 : 28;
            for (int i = begin; i < end; i++)
            {
                var voice = voices[i];
                if (voice.Cue?.Id != id || voice.Entity != entity) continue;
                voice.Position = position;
                voice.Target = gain;
                return;
            }
            if (gain <= .001f || suspended || sfxPercent == 0) return;
            var free = FindVoice(cue);
            if (free != null) StartVoice(free, cue, entity, position, 1, gain);
        }

        public void SilenceWorld(bool ambience)
        {
            for (int i = 6; i < (ambience ? voices.Length : 24); i++)
            {
                var voice = voices[i];
                if (voice == null || voice.Cue == null) continue;
                if (voice.Source.loop) voice.Target = 0;
                else if (SfxClipSet.IsWildlife(voice.Cue.Id)) FadeWildlife(voice);
                else Stop(voice);
            }
        }

        private void MixVoice(Voice voice)
        {
            var cue = voice.Cue;
            var source = voice.Source;
            float trim = cue.Bus switch
            {
                SfxBus.UI => .3162f, SfxBus.Alert => .5012f,
                SfxBus.World => .1585f, _ => .0794f * Mathf.Lerp(1, .7079f, duck)
            };
            float distance = cue.Bus == SfxBus.World ? SpatialGain(cue, voice.Position) : 1;
            float slider=sfxPercent==0?0:sfxInMixer?1:SliderGain(sfxPercent);
            source.volume = Mathf.Clamp01(voice.Gain * slider * trim * distance);
            if (cue.Bus == SfxBus.World)
            {
                Vector3 delta = voice.Position - listenerPosition;
                delta.y = 0;
                source.panStereo = Vector3.Dot(delta.normalized, listenerRight) * Mathf.Lerp(.65f, .2f, 1 - zoom);
            }
        }

        private static void Stop(Voice voice)
        {
            voice.Source.Stop();
            voice.Source.clip = null;
            voice.Source.pitch = 1;
            voice.Source.panStereo = 0;
            voice.Source.volume = 0;
            voice.Cue = null;
            voice.Gain = voice.Target = 0;
        }

        private void LateUpdate()
        {
            if (!ready) return;
            using var profile=MixMarker.Auto();
            if(mixer!=null)
            {
                if(appliedMusic!=musicPercent){musicInMixer=mixer.SetFloat("MusicGain",SliderDb(musicPercent));appliedMusic=musicPercent;}
                if(appliedSfx!=sfxPercent){sfxInMixer=mixer.SetFloat("EffectsGain",SliderDb(sfxPercent));appliedSfx=sfxPercent;}
            }
            float dt = Time.unscaledDeltaTime;
            if (blend < 1)
            {
                blend = Mathf.MoveTowards(blend, 1, dt / MusicFade);
                if (blend == 1)
                {
                    music[1 - active].Stop();
                    if (pending.HasValue)
                    {
                        var next = pending.Value;
                        pending = null;
                        ChangeScore(next);
                    }
                }
            }
            float now = Time.unscaledTime;
            duck = Mathf.MoveTowards(duck, now < duckUntil ? 1 : 0, dt / (now < duckUntil ? .04f : .45f));
            float t = Mathf.SmoothStep(0, 1, blend);
            float musicGain = musicPercent==0 ? 0 : musicInMixer ? 1 : SliderGain(musicPercent);
            backgroundGain=Mathf.MoveTowards(backgroundGain,quietInBackground ? .5623f : 1,dt/.7f);
            float volume = systemSuspended ? 0 : MusicHeadroom * musicGain * Mathf.Lerp(1, .631f, duck) * backgroundGain;
            music[active].volume = volume * t;
            music[1 - active].volume = volume * (1 - t);
            foreach (var voice in voices)
            {
                if (voice.Cue == null) continue;
                bool fadingWildlife = voice.Target == 0 && SfxClipSet.IsWildlife(voice.Cue.Id);
                if (fadingWildlife) voice.Gain = Mathf.MoveTowards(voice.Gain, 0, dt * voice.Fade);
                else if (voice.Source.loop) voice.Gain = Mathf.MoveTowards(voice.Gain, voice.Target, dt / voice.Fade);
                if (!voice.Source.isPlaying || (voice.Source.loop || fadingWildlife) && voice.Gain == 0 && voice.Target == 0)
                    Stop(voice);
                else MixVoice(voice);
            }
            while (alerts.Count > 0 && now - alerts.Peek().at > 2) alerts.Dequeue();
            if (alerts.Count > 0 && FindVoice(catalog[alerts.Peek().id]) != null)
            {
                var cue = alerts.Dequeue();
                Play(cue.id, cue.entity);
            }
        }

        public void ResetAfterLoad()
        {
            if (!ready) return;
            foreach (var voice in voices) Stop(voice);
            recent.Clear();
            localGroups.Clear();
            alerts.Clear();
            nextUi = duckUntil = duck = 0;
#if UNITY_EDITOR || VL_INTERNAL_BUILD
            auditSession++;
#endif
        }

        internal void MarkTick(long tick)
        {
#if UNITY_EDITOR || VL_INTERNAL_BUILD
            auditTick=tick;
#endif
        }

        private void OpenAudit()
        {
#if UNITY_EDITOR || VL_INTERNAL_BUILD
            const string prefix="--m6-sfx-log=";
            foreach(var argument in Environment.GetCommandLineArgs())
            {
                if(!argument.StartsWith(prefix,StringComparison.Ordinal))continue;
                var path=System.IO.Path.GetFullPath(argument.Substring(prefix.Length));
                try
                {
                    System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
                    audit = new System.IO.StreamWriter(path);
                    audit.WriteLine("session,tick,seconds,frame,cue,entity,decision,clip,x,y,z,marker");
                }
                catch(System.IO.IOException e){Debug.LogWarning(e.Message);}
                break;
            }
#endif
        }

        private void Record(SfxId id,long entity,string decision,string clip=null,Vector3 position=default,string marker=null)
        {
#if UNITY_EDITOR || VL_INTERNAL_BUILD
            if(audit!=null)
                audit.WriteLine(FormattableString.Invariant($"{auditSession},{auditTick},{Time.unscaledTime:F4},{Time.frameCount},{id},{entity},{decision},{clip}")
                    +(marker==null?",,,,":FormattableString.Invariant($",{position.x:F3},{position.y:F3},{position.z:F3},{marker}")));
#endif
        }

        private void OnDestroy()
        {
#if UNITY_EDITOR || VL_INTERNAL_BUILD
            audit?.Dispose();
#endif
        }
    }
}
