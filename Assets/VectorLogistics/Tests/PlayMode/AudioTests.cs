using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using VectorLogistics.Runtime;
using VectorLogistics.Core;
namespace VectorLogistics.Tests
{
    public sealed class AudioTests
    {
        [UnityTest]
        public IEnumerator AllFiveMusicStatesUseTheirOwnStreamingClips()
        {
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");
            yield return null;
            var host=Object.FindFirstObjectByType<GameHost>();
            host.enabled=false;
            try
            {
                var channels=host.GetComponents<AudioSource>()
                    .Where(source=>source.outputAudioMixerGroup?.name=="Music").ToArray();
                var fire=new RegionalEvent{Id=1,Kind=RegionalEventKind.Fire,Phase=RegionalEventPhase.Active};
                var accident=new RegionalEvent{Id=2,Kind=RegionalEventKind.Accident,Phase=RegionalEventPhase.Containment};
                var events=new EventState{Fire=fire,Accident=accident};
                var single=new EventState{Fire=fire,Strikes={fire}};
                var states=new[]{
                    (menu:true,outcome:Outcome.Running,events:(EventState)null,name:"Menu"),
                    (menu:false,outcome:Outcome.Running,events:(EventState)null,name:"mus_work_01"),
                    (menu:false,outcome:Outcome.Running,events:single,name:"Tension"),
                    (menu:false,outcome:Outcome.Running,events:events,name:"Critical"),
                    (menu:false,outcome:Outcome.Won,events:events,name:"Result"),
                    (menu:false,outcome:Outcome.LostDeadline,events:events,name:"Result"),
                    (menu:false,outcome:Outcome.LostInsolvency,events:events,name:"Result"),
                };
                AudioSource result=null;
                foreach(var state in states)
                {
                    host.Audio.SetContext(state.menu,state.outcome,state.events);
                    yield return new WaitForSecondsRealtime(1f);
                    var source=channels.Single(channel=>channel.isPlaying);
                    Assert.That(source.clip.name,Is.EqualTo(state.name));
                    Assert.That(source.clip.loadType,Is.EqualTo(AudioClipLoadType.Streaming));
                    Assert.That(source.clip.frequency,Is.EqualTo(48000));
                    Assert.That(source.loop,Is.True);
                    Assert.That(source.spatialBlend,Is.Zero);
                    if(state.outcome==Outcome.Won)result=source;
                    else if(state.outcome!=Outcome.Running)Assert.That(source,Is.SameAs(result));
                }
            }
            finally{host.enabled=true;}
        }

        [UnityTest]
        public IEnumerator PauseMenuKeepsWorkMusicPlayingFromTheSamePosition()
        {
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");
            yield return null;
            var host = Object.FindFirstObjectByType<GameHost>();
            var channels = host.GetComponents<AudioSource>()
                .Where(source => source.outputAudioMixerGroup?.name == "Music").ToArray();
            host.HarnessMode = true;
            try
            {
                host.NewGame(20261101);
                yield return new WaitForSecondsRealtime(1f);
                var work = channels.Single(source => source.isPlaying);
                Assert.That(work.clip.name, Is.EqualTo("mus_work_01"));
                int beforePause = work.timeSamples;

                host.Ui.Show("menu");
                Assert.That(host.Ui.Page, Is.EqualTo("menu"));
                yield return new WaitForSecondsRealtime(1f);
                Assert.That(channels.Single(source => source.isPlaying), Is.SameAs(work));
                Assert.That(work.clip.name, Is.EqualTo("mus_work_01"));
                Assert.That(work.timeSamples, Is.GreaterThan(beforePause));
                int beforeResume = work.timeSamples;

                host.Ui.Close();
                Assert.That(host.Ui.Page, Is.Empty);
                yield return new WaitForSecondsRealtime(1f);
                Assert.That(channels.Single(source => source.isPlaying), Is.SameAs(work));
                Assert.That(work.clip.name, Is.EqualTo("mus_work_01"));
                Assert.That(work.timeSamples, Is.GreaterThan(beforeResume));
            }
            finally
            {
                host.HarnessMode = false;
            }
        }

        [Test]public void I08_ConcurrentSettingsWritersKeepACompleteDocument()
        {
            string root=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"vl-settings-"+System.Guid.NewGuid().ToString("N"));var first=new SettingsStore(root);var second=new SettingsStore(root);
            for(int i=0;i<8;i++){var a=System.Threading.Tasks.Task.Run(()=>first.Save(new HostSettings{Music=20}));var b=System.Threading.Tasks.Task.Run(()=>second.Save(new HostSettings{Music=80}));System.Threading.Tasks.Task.WaitAll(a,b);int music=first.Load().Music;Assert.That(music==20||music==80,Is.True);}
        }
        [UnityTest]public IEnumerator I08_MuteAndLoadResetAreIndependentOfLogicalState()
        {
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");yield return null;var host=Object.FindFirstObjectByType<GameHost>();host.NewGame(20261101);host.SetSpeed(0);var hash=host.Simulation.ComputeLogicalHash();
            Assert.That(host.Content.ReviewAudio.Length,Is.EqualTo(7));Assert.That(host.Content.AudioApproved,Is.True);Assert.That(host.Content.Mixer.FindMatchingGroups("Music").Length,Is.EqualTo(1));Assert.That(host.Content.Mixer.FindMatchingGroups("Master/SFX").Select(group=>group.name),Is.EquivalentTo(new[]{"SFX","UI","Alert","World","Ambience"}));
            Assert.That(host.Audio.CatalogCount,Is.EqualTo(91));Assert.That(host.Audio.VoiceCount,Is.EqualTo(28));
            host.Audio.Play(SfxId.ui_confirm);host.Audio.ResetAfterLoad();Assert.That(host.GetComponents<AudioSource>().Where(x=>!x.loop).All(x=>!x.isPlaying),Is.True);
            host.Settings.Music=0;host.Settings.Sfx=0;host.ApplySettings();yield return null;Assert.That(host.GetComponents<AudioSource>().All(x=>x.volume==0),Is.True);Assert.That(host.Simulation.ComputeLogicalHash(),Is.EqualTo(hash));
            host.Settings.Music=50;host.Settings.Sfx=70;host.ApplySettings();
        }

        [UnityTest]
        public IEnumerator WildlifeUsesTwoPositionalVoicesAndYieldsToWorldSounds()
        {
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");
            yield return null;
            var host=Object.FindFirstObjectByType<GameHost>();
            host.NewGame(20261101);
            host.SetSpeed(0);
            host.enabled=false;
            try
            {
                var audio=host.Audio;
                host.Settings.Sfx=100;
                audio.Apply(host.Settings);
                audio.Suspend(false);
                audio.ResetAfterLoad();
                audio.SetListener(host.World,host.CameraController);
                var position=host.CameraController.Target;
                var wildlife=host.Content.GameplaySfx.Where(cue=>SfxClipSet.IsWildlife(cue.Id)).ToArray();
                Assert.That(wildlife.Length,Is.EqualTo(6));
                Assert.That(wildlife.All(cue=>cue.Bus==SfxBus.World&&!cue.Loop&&cue.Clips.Length==SfxClipSet.WildlifeTakeCount(cue.Id)&&
                    cue.Clips.All(clip=>clip.channels==1&&clip.frequency==48000&&clip.length>0)),Is.True);
                const SfxId call=SfxId.wildlife_crow_call,hoof=SfxId.wildlife_deer_hoof;
                Assert.That(audio.PlayWildlife(hoof,-1,position+Vector3.right*19,"walk-contact"),Is.False);
                Assert.That(audio.PlayWildlife(call,-1,position,"ground-idle"),Is.True);
                Assert.That(audio.PlayWildlife(hoof,-1,position,"walk-contact"),Is.False);
                Assert.That(audio.PlayWildlife(hoof,-2,position,"walk-contact"),Is.True);
                Assert.That(audio.PlayWildlife(hoof,-3,position,"walk-contact"),Is.False);
                var sources=host.GetComponents<AudioSource>();
                int PlayingWildlife()=>sources.Count(source=>source.isPlaying&&source.clip.name.StartsWith("wildlife_"));
                Assert.That(PlayingWildlife(),Is.EqualTo(2));
                for(int id=1;id<=10;id++)audio.Play(SfxId.step_road,id,position);
                Assert.That(PlayingWildlife(),Is.Zero);
                Assert.That(audio.PlayWildlife(call,-4,position,"ground-idle"),Is.False);
                audio.ResetAfterLoad();
                Assert.That(audio.PlayWildlife(call,-5,position,"ground-idle"),Is.True);
                audio.SilenceWorld(false);
                Assert.That(PlayingWildlife(),Is.EqualTo(1));
                yield return new WaitForSecondsRealtime(.22f);
                Assert.That(PlayingWildlife(),Is.Zero);
                host.Settings.Sfx=0;
                audio.Apply(host.Settings);
                Assert.That(audio.PlayWildlife(call,-6,position,"ground-idle"),Is.False);
            }
            finally
            {
                host.Settings.Sfx=70;
                host.Audio.Apply(host.Settings);
                host.enabled=true;
            }
        }

        [UnityTest]
        public IEnumerator CommandQueueAndReceiptHaveDistinctSoundsAndDoNotReplay()
        {
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");
            yield return null;
            var host=Object.FindFirstObjectByType<GameHost>();
            Assert.That(host,Is.Not.Null);
            host.NewGame(20261101);
            host.SetSpeed(0);
            host.Settings.Sfx=100;
            host.Audio.Apply(host.Settings);
            yield return new WaitForSecondsRealtime(.2f);
            int before=host.Audio.PlayedCount;
            var goods=new GoodsLine{Resource=Resource.Boards,Quantity=1};
            var quote=IndustryMarket.QuoteOrder(host.Config,host.State,new[]{goods});
            host.Audio.Gesture(()=>host.Submit(new GameCommand{
                Kind=CommandKind.OrderGoods,Goods={goods},
                Industry=new IndustryCommand{Action=IndustryAction.OrderGoods,MaximumCost=quote.Total}}));
            Assert.That(host.Audio.PlayedCount,Is.EqualTo(before));
            yield return new WaitForSecondsRealtime(.22f);
            Assert.That(host.Audio.LastPlayed,Is.EqualTo(SfxId.ui_queue));

            // The pending command survives the save, along with its eventual result, but the queue sound does not.
            var snapshot=host.Simulation.Capture();
            var restored=Simulation.Restore(host.Config,snapshot);
            int beforeRestore=host.Audio.PlayedCount;
            host.InstallSimulation(restored);
            Assert.That(host.GetComponents<AudioSource>().Where(source=>!source.loop).All(source=>!source.isPlaying),Is.True);
            yield return new WaitForSecondsRealtime(.22f);
            Assert.That(host.Audio.PlayedCount,Is.EqualTo(beforeRestore));

            var result=host.Simulation.Step(true);
            Assert.That(result.Commands.Single().Status,Is.EqualTo(ReceiptStatus.Accepted),result.Commands.Single().Reason.ToString());
            host.Observe(result);
            host.RefreshState();
            Assert.That(host.Audio.LastPlayed,Is.EqualTo(SfxId.order_paid));
            int after=host.Audio.PlayedCount;
            host.Observe(result);
            host.RefreshState();
            Assert.That(host.Audio.PlayedCount,Is.EqualTo(after));
            Assert.That(host.Content.Mixer.GetFloat("EffectsGain",out float gain),Is.True);
            Assert.That(gain,Is.EqualTo(0).Within(.01));

            int arrivals=host.Audio.PlayedCount;
            for(int id=1;id<=12;id++)host.Audio.Play(SfxId.order_arrival,id);
            Assert.That(host.Audio.PlayedCount,Is.EqualTo(arrivals+1));
        }
    }
}
