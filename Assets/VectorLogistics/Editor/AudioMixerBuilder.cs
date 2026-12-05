using System;
using System.Reflection;
using System.Linq;
using UnityEditor;
using UnityEngine.Audio;
namespace VectorLogistics.Editor
{
    public static class AudioMixerBuilder
    {
        public static AudioMixer Build()
        {
            string path=ContentBuilder.Root+"/Audio/M0Mixer.mixer";var mixer=AssetDatabase.LoadAssetAtPath<AudioMixer>(path);
            var type=typeof(UnityEditor.Editor).Assembly.GetType("UnityEditor.Audio.AudioMixerController",true);
            if(mixer==null)mixer=(AudioMixer)type.GetMethod("CreateMixerControllerAtPath",BindingFlags.Public|BindingFlags.Static).Invoke(null,new object[]{path});
            object parent=type.GetProperty("masterGroup").GetValue(mixer);
            var music=EnsureGroup(mixer,type,parent,"Music");
            var effects=EnsureGroup(mixer,type,parent,"SFX");
            foreach(string name in new[]{"UI","Alert","World","Ambience"})EnsureGroup(mixer,type,effects,name);
            ExposeVolume(mixer,type,music,"MusicGain");
            ExposeVolume(mixer,type,effects,"EffectsGain");
            EditorUtility.SetDirty(mixer);
            AssetDatabase.SaveAssets();
            return mixer;
        }

        private static AudioMixerGroup EnsureGroup(AudioMixer mixer,Type type,object parent,string name)
        {
            var groups=mixer.FindMatchingGroups(name).Where(group=>group.name==name).ToArray();
            if(groups.Length==1)return groups[0];
            if(groups.Length>1)throw new InvalidOperationException("Duplicate mixer group: "+name);
            var group=type.GetMethod("CreateNewGroup").Invoke(mixer,new object[]{name,false});
            type.GetMethod("AddChildToParent").Invoke(mixer,new[]{group,parent});
            return (AudioMixerGroup)group;
        }

        private static void ExposeVolume(AudioMixer mixer,Type type,AudioMixerGroup group,string name)
        {
            const BindingFlags binding=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
            var property=type.GetProperty("exposedParameters",binding);
            var values=(Array)property.GetValue(mixer);
            Type parameter=values.GetType().GetElementType();
            var guidField=parameter.GetField("guid",binding);
            var nameField=parameter.GetField("name",binding);
            object guid=group.GetType().GetMethod("GetGUIDForVolume",binding).Invoke(group,null);
            for(int i=0;i<values.Length;i++)
            {
                if(!Equals(guidField.GetValue(values.GetValue(i)),guid))continue;
                if((string)nameField.GetValue(values.GetValue(i))==name)return;
                var item=values.GetValue(i);
                nameField.SetValue(item,name);
                values.SetValue(item,i);
                property.SetValue(mixer,values);
                return;
            }
            var entries=Array.CreateInstance(parameter,values.Length+1);
            Array.Copy(values,entries,values.Length);
            var added=Activator.CreateInstance(parameter);
            guidField.SetValue(added,guid);
            nameField.SetValue(added,name);
            entries.SetValue(added,values.Length);
            property.SetValue(mixer,entries);
        }
    }
}
