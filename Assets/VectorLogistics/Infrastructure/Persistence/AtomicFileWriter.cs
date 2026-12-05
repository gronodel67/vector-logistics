using System;
using System.IO;
namespace VectorLogistics.Infrastructure
{
    public static class AtomicFileWriter
    {
        // Fault hook is internal tooling supplied by tests, never deserialized.
        public static void Write(string target,string backup,byte[] bytes,Action<byte[]> validate,Action<int> fault=null,Action<byte[]> validateOld=null)
        {
            string temp=target+"."+Guid.NewGuid().ToString("N")+".tmp";
            Action<int> checkpoint=i=>{if(fault!=null)fault(i);};
            try
            {
                checkpoint(1);checkpoint(15);checkpoint(17);checkpoint(18);
                using(var file=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None,65536,FileOptions.WriteThrough))
                {
                    checkpoint(2);file.Write(bytes,0,48);
                    int start=48,block=Math.Max(1,(bytes.Length-48)/3);
                    for(int part=0;part<3;part++){checkpoint(3+part);int amount=part==2?bytes.Length-start:Math.Min(block,bytes.Length-start);file.Write(bytes,start,amount);start+=amount;if(part==1)checkpoint(16);}
                    checkpoint(6);file.Flush(true);checkpoint(7);
                }
                checkpoint(8);var readback=ReadBounded(temp);checkpoint(9);validate(readback);checkpoint(10);checkpoint(20);checkpoint(11);
                if(File.Exists(target))
                {
                    // An invalid target must never rotate into the last-good backup.
                    Replace(temp,target,backup,path=>(validateOld??validate)(ReadBounded(path)),checkpoint);
                }
                else File.Move(temp,target);
                checkpoint(12);checkpoint(14);
            }
            finally {try{if(File.Exists(temp))File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}}
        }
        internal static void WriteStream(string target,string backup,Action<Stream> write,Action<string> validate,Action<int> fault,Action<string> validateOld)
        {
            string temp=target+"."+Guid.NewGuid().ToString("N")+".tmp";
            void Checkpoint(int number) => fault?.Invoke(number);
            try
            {
                Checkpoint(1);Checkpoint(15);Checkpoint(17);Checkpoint(18);
                using(var file=new FileStream(temp,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,65536))
                {
                    Checkpoint(2);Checkpoint(3);write(file);Checkpoint(4);Checkpoint(16);Checkpoint(5);
                    Checkpoint(6);file.Flush(true);Checkpoint(7);
                }
                Checkpoint(8);Checkpoint(9);Checkpoint(19);validate(temp);Checkpoint(10);Checkpoint(20);Checkpoint(11);
                if(File.Exists(target))Replace(temp,target,backup,validateOld,Checkpoint);
                else File.Move(temp,target);
                Checkpoint(12);Checkpoint(14);
            }
            finally {try{if(File.Exists(temp))File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}}
        }
        private static void Replace(string temp,string target,string backup,Action<string> validate,Action<int> fault)
        {
            bool oldValid=true;
            try{validate(target);}catch(InvalidDataException){oldValid=false;}catch(InvalidOperationException){oldValid=false;}
            if(!oldValid && File.Exists(backup))validate(backup);
            fault(13);
            File.Replace(temp,target,oldValid?backup:null,true);
        }
        public static byte[] ReadBounded(string path)
        {
            using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))
            {
                if(file.Length<48||file.Length>StrictJson.MaximumRivalPayload+48)throw new InvalidDataException("SaveLimitsExceeded");
                var header=new byte[SaveValidator.HeaderLength];
                using(var reader=new BinaryReader(file,System.Text.Encoding.UTF8,true))
                    if(reader.Read(header,0,header.Length)!=header.Length)throw new EndOfStreamException();
                int version=BitConverter.ToInt32(header,8);
                if(file.Length>StrictJson.PayloadLimit(version)+SaveValidator.HeaderLength)throw new InvalidDataException("SaveLimitsExceeded");
                var bytes=new byte[(int)file.Length];
                Buffer.BlockCopy(header,0,bytes,0,header.Length);
                int read=header.Length;
                while(read<bytes.Length)
                {
                    int amount=file.Read(bytes,read,bytes.Length-read);
                    if(amount==0)throw new EndOfStreamException();
                    read+=amount;
                }
                return bytes;
            }
        }
    }
}
