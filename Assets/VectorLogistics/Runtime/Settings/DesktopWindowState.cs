using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace VectorLogistics.Runtime
{
    internal sealed class DesktopWindowState : IDisposable
    {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        private IntPtr window;

        public bool IsMinimized()
        {
            if(window==IntPtr.Zero||!IsWindow(window))
            {
                using var process=Process.GetCurrentProcess();
                window=process.MainWindowHandle;
            }
            return window!=IntPtr.Zero&&IsIconic(window);
        }

        [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr window);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
        public void Dispose(){}
#elif UNITY_STANDALONE_LINUX && !UNITY_EDITOR
        private const string Xcb="libxcb.so.1";
        private IntPtr connection;
        private uint window,root,clients,pidProperty,state,hidden,wmState;
        private bool unavailable;
        private double nextDiscovery;

        public bool IsMinimized()
        {
            if(unavailable)return false;
            if(connection==IntPtr.Zero&&!OpenDisplay())return false;
            if(window==0)
            {
                double now=HostSuspension.NowSeconds;
                if(now<nextDiscovery)return false;
                nextDiscovery=now+1;
                FindWindow();
            }
            if(window==0)return false;
            var states=Property(window,state,128);
            if(states==null){window=0;return false;}
            if(Array.IndexOf(states,unchecked((int)hidden))>=0)return true;
            var legacy=Property(window,wmState,2);
            return legacy!=null&&legacy.Length>0&&legacy[0]==3; // ICCCM IconicState
        }

        private bool OpenDisplay()
        {
            int screen;
            try{connection=xcb_connect(IntPtr.Zero,out screen);}
            catch(DllNotFoundException){unavailable=true;return false;}
            if(connection==IntPtr.Zero||xcb_connection_has_error(connection)!=0)
            {Dispose();unavailable=true;return false;}
            var roots=xcb_setup_roots_iterator(xcb_get_setup(connection));
            while(screen-- > 0&&roots.Remaining>0)xcb_screen_next(ref roots);
            if(roots.Remaining<=0){Dispose();unavailable=true;return false;}
            root=unchecked((uint)Marshal.ReadInt32(roots.Data));
            clients=Atom("_NET_CLIENT_LIST");
            pidProperty=Atom("_NET_WM_PID");
            state=Atom("_NET_WM_STATE");
            hidden=Atom("_NET_WM_STATE_HIDDEN");
            wmState=Atom("WM_STATE");
            return true;
        }

        private uint Atom(string name)
        {
            var cookie=xcb_intern_atom(connection,0,(ushort)name.Length,name);
            IntPtr reply=xcb_intern_atom_reply(connection,cookie,out var error);
            try{return reply==IntPtr.Zero?0:unchecked((uint)Marshal.ReadInt32(reply,8));}
            finally{FreeReply(reply,error);}
        }

        private void FindWindow()
        {
            using var process=Process.GetCurrentProcess();
            int processId=process.Id;
            var listed=Property(root,clients,4096);
            if(listed!=null&&listed.Length>0)
            {
                window=FindOwnedWindow(listed,processId);
                return;
            }
            var children=Children(root);
            window=FindOwnedWindow(children,processId);
            if(window!=0)return;
            // Some X11 window managers reparent clients without exposing a client list.
            foreach(int frame in children)
            {
                window=FindOwnedWindow(Children(unchecked((uint)frame)),processId);
                if(window!=0)return;
            }
        }

        private uint FindOwnedWindow(int[] candidates,int processId)
        {
            foreach(int candidate in candidates)
            {
                var ids=Property(unchecked((uint)candidate),pidProperty,1);
                if(ids!=null&&ids.Length==1&&ids[0]==processId)return unchecked((uint)candidate);
            }
            return 0;
        }

        private int[] Property(uint target,uint atom,uint length)
        {
            var cookie=xcb_get_property(connection,0,target,atom,0,0,length);
            IntPtr reply=xcb_get_property_reply(connection,cookie,out var error);
            try
            {
                if(reply==IntPtr.Zero)return null;
                if(Marshal.ReadByte(reply,1)!=32)return Array.Empty<int>();
                return ReadValues(xcb_get_property_value(reply),xcb_get_property_value_length(reply)/4);
            }
            finally{FreeReply(reply,error);}
        }

        private int[] Children(uint parent)
        {
            var cookie=xcb_query_tree(connection,parent);
            IntPtr reply=xcb_query_tree_reply(connection,cookie,out var error);
            try{return reply==IntPtr.Zero?Array.Empty<int>():ReadValues(xcb_query_tree_children(reply),xcb_query_tree_children_length(reply));}
            finally{FreeReply(reply,error);}
        }

        private static int[] ReadValues(IntPtr data,int count)
        {
            if(count<=0)return Array.Empty<int>();
            var values=new int[count];
            Marshal.Copy(data,values,0,count);
            return values;
        }

        private static void FreeReply(IntPtr reply,IntPtr error){free(reply);free(error);}
        public void Dispose(){if(connection!=IntPtr.Zero){xcb_disconnect(connection);connection=IntPtr.Zero;}}

        [StructLayout(LayoutKind.Sequential)] private struct Cookie { public uint Sequence; }
        [StructLayout(LayoutKind.Sequential)] private struct ScreenIterator { public IntPtr Data; public int Remaining,Index; }
        [DllImport(Xcb)] private static extern IntPtr xcb_connect(IntPtr display,out int screen);
        [DllImport(Xcb)] private static extern int xcb_connection_has_error(IntPtr c);
        [DllImport(Xcb)] private static extern void xcb_disconnect(IntPtr c);
        [DllImport(Xcb)] private static extern IntPtr xcb_get_setup(IntPtr c);
        [DllImport(Xcb)] private static extern ScreenIterator xcb_setup_roots_iterator(IntPtr setup);
        [DllImport(Xcb)] private static extern void xcb_screen_next(ref ScreenIterator iterator);
        [DllImport(Xcb)] private static extern Cookie xcb_intern_atom(IntPtr c,byte onlyIfExists,ushort length,string name);
        [DllImport(Xcb)] private static extern IntPtr xcb_intern_atom_reply(IntPtr c,Cookie cookie,out IntPtr error);
        [DllImport(Xcb)] private static extern Cookie xcb_get_property(IntPtr c,byte delete,uint window,uint property,uint type,uint offset,uint length);
        [DllImport(Xcb)] private static extern IntPtr xcb_get_property_reply(IntPtr c,Cookie cookie,out IntPtr error);
        [DllImport(Xcb)] private static extern IntPtr xcb_get_property_value(IntPtr reply);
        [DllImport(Xcb)] private static extern int xcb_get_property_value_length(IntPtr reply);
        [DllImport(Xcb)] private static extern Cookie xcb_query_tree(IntPtr c,uint parent);
        [DllImport(Xcb)] private static extern IntPtr xcb_query_tree_reply(IntPtr c,Cookie cookie,out IntPtr error);
        [DllImport(Xcb)] private static extern IntPtr xcb_query_tree_children(IntPtr reply);
        [DllImport(Xcb)] private static extern int xcb_query_tree_children_length(IntPtr reply);
        [DllImport("libc")] private static extern void free(IntPtr data);
#else
        public bool IsMinimized()=>false;
        public void Dispose(){}
#endif
    }
}
