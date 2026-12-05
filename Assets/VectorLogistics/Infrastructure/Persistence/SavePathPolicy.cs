using System;
using System.IO;
using System.Text.RegularExpressions;
namespace VectorLogistics.Infrastructure
{
    public sealed class SavePathPolicy
    {
        public readonly string Root;
        public SavePathPolicy(string root)
        {
            Root=Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar);
            CheckParents(Root);Directory.CreateDirectory(Root);CheckParents(Root);
        }
        public string Slot(string slot,bool backup=false)
        {
            if(!IsValidSlot(slot))throw new InvalidDataException("SaveInvariantFailed");
            CheckParents(Root);string path=Path.GetFullPath(Path.Combine(Root,slot+(backup?".bak":".vlsave")));
            if(!string.Equals(Path.GetDirectoryName(path),Root,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("SaveInvariantFailed");
            if((File.Exists(path)||Directory.Exists(path)) && (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("SaveInvariantFailed");return path;
        }
        public static bool IsValidSlot(string slot) => slot != null &&
            Regex.IsMatch(slot, "\\A[A-Za-z0-9_-]{1,32}\\z", RegexOptions.CultureInvariant);
        private static void CheckParents(string path)
        {
            for(var current=new DirectoryInfo(path);current!=null;current=current.Parent)
                if(current.Exists && (current.Attributes&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("SaveInvariantFailed");
        }
    }
}
