using System; using System.Collections.Generic; using System.Diagnostics; using System.IO; using System.Runtime.InteropServices;
public static class Ram {
 [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(int a,bool b,int c); [DllImport("kernel32.dll")] static extern bool ReadProcessMemory(IntPtr h,IntPtr a,byte[] b,IntPtr n,out IntPtr g); [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
 [StructLayout(LayoutKind.Sequential)] struct M { public IntPtr Base,Alloc; public int AP; public int pad; public IntPtr Size; public int State,Prot,Type; public int pad2; }
 [DllImport("kernel32.dll")] static extern IntPtr VirtualQueryEx(IntPtr h,IntPtr a,out M m,IntPtr n);
 public static byte[][] Read(int pid){ IntPtr h=OpenProcess(0x410,false,pid); byte[] m1=null,m2=null; long a=0; M m; var t=new byte[6]; IntPtr g;
  while(VirtualQueryEx(h,(IntPtr)a,out m,(IntPtr)Marshal.SizeOf(typeof(M)))!=IntPtr.Zero){ long n=(long)m.Size; if(m.Type==0x40000&&m.State==0x1000){
    if(m1==null&&n==0x2000000&&ReadProcessMemory(h,m.Base,t,(IntPtr)6,out g)&&t[0]=='R'&&t[1]=='4'&&t[2]=='Q'){ m1=new byte[n]; ReadProcessMemory(h,m.Base,m1,(IntPtr)n,out g); }
    else if(m1!=null&&m2==null&&n==0x4000000){ m2=new byte[n]; ReadProcessMemory(h,m.Base,m2,(IntPtr)n,out g); } }
   long next=(long)m.Base+n; if(next<=a) break; a=next; } CloseHandle(h); return new[]{m1,m2}; }
}
