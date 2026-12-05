"""Render the historical M6 instrumental cues into an evidence directory."""
import hashlib
import json
import math
import subprocess
import tempfile
import wave
from array import array
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / "out/M6/historical-audio"
RATE = 24000
TAU = 2 * math.pi
MENU = ((45,57,60,64,71),(41,53,57,60,67),(48,55,60,64,67),(43,55,59,62,69))
PRESSURE = ((38,50,53,57,60),(34,46,50,53,57),(36,48,51,55,58),(33,45,49,52,57))
RESULT = ((45,57,60,64,69),(48,55,60,64,71),(53,57,60,65,72),(45,57,60,64,76))


def frequency(midi):
    return 440 * 2 ** ((midi - 69) / 12)


def instrument(t, note, dur, kind):
    if not 0 <= t < dur:
        return 0
    phase = TAU * frequency(note) * t
    if kind == "pad":
        env = min(1, t / .46, (dur-t) / .6)
        return env * (math.sin(phase) + .23 * math.sin(phase*2+.22*math.sin(TAU*1.15*t))
                      + .11*math.sin(phase*3.0009))
    if kind == "pluck":
        env = min(1, t / .018, (dur-t) / .20) * math.exp(-2.3*t)
        return env * (math.sin(phase+.44*math.exp(-8*t)*math.sin(phase*2.003))+.22*math.sin(phase*2))
    return min(1,t/.055,(dur-t)/.19) * math.exp(-1.8*t) * (math.sin(phase)+.21*math.sin(phase*2))


def score(progression, beat, drive=False):
    bar = beat*4
    span = 8*bar
    events = []
    for i in range(8):
        chord = progression[i%len(progression)]
        start = i*bar
        for pan, note in zip((-.48,.05,.51), chord[1:4]):
            events.append((start,bar,note,"pad",.046,pan))
        for step in ((0,1,2,3) if drive else (0,2)):
            events.append((start+step*beat,beat*1.38,chord[0],"bass",.113 if drive else .074,0))
        for step, tone in enumerate((1,3,2,4,2,3,4,2)):
            if drive and step in (1,5):
                continue
            events.append((start+step*beat/2,beat*1.7,chord[tone]+12,"pluck",.095,(-.26,.27)[step%2]))
    channels = [array('f',[0])*round(span*RATE) for _ in range(2)]
    for start, length, note, kind, gain, pan in events:
        start_index=round(start*RATE)
        for n in range(min(round(length*RATE),len(channels[0])-start_index)):
            time=n/RATE
            value=gain*instrument(time,note,length,kind)
            i=start_index+n
            channels[0][i]+=value*math.sqrt(.5-pan*.5)
            channels[1][i]+=value*math.sqrt(.5+pan*.5)
    return channels


def encode(name, channels):
    samples=array('h')
    count=len(channels[0])
    for i in range(count):
        time=min(i,count-1-i)/RATE
        fade=min(1,time/.055)
        for channel in channels:
            samples.append(int(max(-.8,min(.8,channel[i]*fade))*32767))
    with tempfile.TemporaryDirectory() as directory:
        pcm=Path(directory)/'cue.wav'
        with wave.open(str(pcm),'wb') as handle:
            handle.setparams((len(channels),2,RATE,0,'NONE','not compressed'))
            handle.writeframes(samples.tobytes())
        file=OUT/(name+'.ogg')
        subprocess.run(["ffmpeg","-hide_banner","-loglevel","error","-y","-i",
                        str(pcm),"-c:a","libvorbis","-q:a","5",str(file)],check=True)
        return {"path":file.relative_to(ROOT).as_posix(),
                "sha256":hashlib.sha256(file.read_bytes()).hexdigest()}


if __name__=="__main__":
    OUT.mkdir(parents=True,exist_ok=True)
    rows=[encode("Menu",score(MENU,.65)),encode("Tension",score(PRESSURE,.47,True)),
          encode("Result",score(RESULT,.69))]
    provenance={"author":"Vector Logistics project","source":"scripts/generate-m6-audio.py",
                "created":"2026-11-26","rights":"Original project work", "assets":rows}
    (OUT/"M6_AUDIO.json").write_text(json.dumps(provenance,indent=2)+"\n",encoding="utf-8")
