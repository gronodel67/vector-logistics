using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine.InputSystem;

namespace VectorLogistics.Runtime
{
    [Serializable]
    public sealed class ControlOverride
    {
        public string Id;
        public string Path;
    }

    public sealed class InputBindings
    {
        public sealed class Slot
        {
            public readonly InputAction Action;
            public readonly int Index;
            public readonly string Label,Group;
            public string Id=>Action.bindings[Index].id.ToString();
            public string DefaultPath=>Action.bindings[Index].path??"";
            public string Path=>Action.bindings[Index].effectivePath??"";
            public bool Optional=>DefaultPath.Length==0||Action.name=="FocusEntrance";

            internal Slot(InputAction action,int index,string label,string group)
            {
                Action=action;
                Index=index;
                Label=label;
                Group=group;
            }
        }

        private const string KeyboardPrefix="<Keyboard>/",MousePrefix="<Mouse>/";
        private readonly Slot[] slots;
        public IReadOnlyList<Slot> Slots=>slots;

        public InputBindings(InputActionAsset asset)
        {
            var list=new List<Slot>();
            string[] directions={"up","down","left","right"};
            for(int i=0;i<4;i++)
            {
                Add("Pan",i+1,directions[i],"camera");
                Add("Pan",i+6,directions[i]+"Alt","camera");
            }
            Add("Rotate",1,"turnLeft","camera");
            Add("Rotate",2,"turnRight","camera");
            foreach(string name in new[]{"Drag","Orbit","ZoomIn","ZoomOut","FocusEntrance"})
                Add(name,0,name,"camera");
            foreach(string name in new[]{"Interact","Pause","Speed1","Speed2","Speed4","OpenBuild","RotateBuilding","Cancel","Save","FrameOverlay"})
                Add(name,0,name,"game");
            slots=list.ToArray();

            void Add(string name,int index,string label,string group)
            {
                var action=asset.FindAction(name);
                if(action!=null&&action.bindings.Count>index)list.Add(new Slot(action,index,"binding."+label,"binding."+group));
            }
        }

        public string Display(Slot slot,LocalizationCatalog catalog)
        {
            switch(slot.Path)
            {
                case "":return catalog.Text("binding.none");
                case "<Mouse>/leftButton":return catalog.Text("binding.mouseLeft");
                case "<Mouse>/rightButton":return catalog.Text("binding.mouseRight");
                case "<Mouse>/middleButton":return catalog.Text("binding.mouseMiddle");
                case "<Mouse>/backButton":return catalog.Text("binding.mouseBack");
                case "<Mouse>/forwardButton":return catalog.Text("binding.mouseForward");
                default:return slot.Action.GetBindingDisplayString(slot.Index);
            }
        }

        public string Display(string action,LocalizationCatalog catalog)
        {
            var slot=slots.FirstOrDefault(item=>item.Action.name==action);
            return slot==null?catalog.Text("binding.none"):Display(slot,catalog);
        }

        public static bool Accepts(Slot slot,string path)
        {
            if(path==null)return false;
            if(path==slot.DefaultPath||path.Length==0&&slot.Optional)return true;
            if(path.StartsWith(KeyboardPrefix,StringComparison.Ordinal))
            {
                string name=path.Substring(KeyboardPrefix.Length);
                if(name.Length==1&&name[0]>='0'&&name[0]<='9')return true;
                if(name.Length==0||name.StartsWith("digit",StringComparison.OrdinalIgnoreCase)||
                    !Enum.TryParse(name,true,out Key key)||!Enum.IsDefined(typeof(Key),key)||!char.IsLetter(name[0]))return false;
                return key!=Key.None&&key!=Key.Escape&&key!=Key.Tab&&key!=Key.Enter&&key!=Key.NumpadEnter&&
                    key!=Key.LeftShift&&key!=Key.RightShift&&key!=Key.LeftCtrl&&key!=Key.RightCtrl&&
                    key!=Key.LeftAlt&&key!=Key.RightAlt&&key!=Key.LeftMeta&&key!=Key.RightMeta;
            }
            if(!path.StartsWith(MousePrefix,StringComparison.Ordinal))return false;
            if(slot.Action.name!="Drag"&&slot.Action.name!="Orbit"&&slot.Action.name!="Interact")return false;
            return path=="<Mouse>/rightButton"||path=="<Mouse>/middleButton"||
                path=="<Mouse>/backButton"||path=="<Mouse>/forwardButton";
        }

        public Slot Conflict(Slot slot,string path)
        {
            return path.Length==0?null:slots.FirstOrDefault(item=>item!=slot&&
                string.Equals(item.Path,path,StringComparison.OrdinalIgnoreCase));
        }

        internal ControlOverride[] With(Slot slot,string path)
        {
            return slots.Select(item=>new ControlOverride{Id=item.Id,Path=item==slot?path:item.Path})
                .Where((entry,index)=>entry.Path!=slots[index].DefaultPath).ToArray();
        }

        internal void Load(ControlOverride[] overrides)
        {
            if(overrides.Length>slots.Length)return;
            var paths=new Dictionary<Slot,string>();
            foreach(var entry in overrides)
            {
                var slot=entry==null?null:slots.FirstOrDefault(item=>item.Id==entry.Id);
                if(slot==null||!Accepts(slot,entry.Path)||!paths.TryAdd(slot,entry.Path))return;
            }
            var used=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Slot missingEntrance=null;
            foreach(var slot in slots)
            {
                if(slot.Action.name=="FocusEntrance"&&!paths.ContainsKey(slot))
                {
                    missingEntrance=slot;
                    continue;
                }
                string path=paths.TryGetValue(slot,out string value)?value:slot.DefaultPath;
                if(path.Length>0&&!used.Add(path))return;
            }
            if(missingEntrance!=null&&used.Contains(missingEntrance.DefaultPath))paths.Add(missingEntrance,"");
            foreach(var slot in slots)
            {
                if(paths.TryGetValue(slot,out string path))slot.Action.ApplyBindingOverride(slot.Index,path);
                else slot.Action.RemoveBindingOverride(slot.Index);
            }
        }
    }
}
