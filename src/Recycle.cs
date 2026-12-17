using System.Runtime.InteropServices;
namespace CleanLite;

// Shell file operations run on one STA. Only the exact previewed files are submitted.
[ComImport,Guid("947AAB5F-0A5C-4C13-B4D6-4BF7836FC9F8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IFileOperation {
    void Advise(IntPtr sink,out uint cookie);
    void Unadvise(uint cookie);
    void SetOperationFlags(uint flags);
    void SetProgressMessage(IntPtr msg);
    void SetProgressDialog(IntPtr dialog);
    void SetProperties(IntPtr properties);
    void SetOwnerWindow(IntPtr hwnd);
    void ApplyPropertiesToItem(IntPtr item);
    void ApplyPropertiesToItems(IntPtr items);
    void RenameItem(IntPtr a,IntPtr b,IntPtr c);
    void RenameItems(IntPtr a,IntPtr b);
    void MoveItem(IntPtr a,IntPtr b,IntPtr c,IntPtr d);
    void MoveItems(IntPtr a,IntPtr b);
    void CopyItem(IntPtr a,IntPtr b,IntPtr c,IntPtr d);
    void CopyItems(IntPtr a,IntPtr b);
    void DeleteItem(IntPtr item,[MarshalAs(UnmanagedType.Interface)] ISink sink);
    void DeleteItems(IntPtr items);
    void NewItem(IntPtr a,uint b,IntPtr c,IntPtr d,IntPtr e);
    void PerformOperations();
    void GetAnyOperationsAborted([MarshalAs(UnmanagedType.Bool)]out bool aborted);
}
[ComVisible(true),InterfaceType(ComInterfaceType.InterfaceIsIUnknown),Guid("04B0F1A7-9490-44BC-96E1-4296A31252E2")]
public interface ISink {
    void StartOperations();void FinishOperations(int hr);
    void PreRenameItem(uint f,IntPtr a,IntPtr b);
    void PostRenameItem(uint f,IntPtr a,IntPtr b,int hr,IntPtr item);
    void PreMoveItem(uint f,IntPtr a,IntPtr b,IntPtr c);
    void PostMoveItem(uint f,IntPtr a,IntPtr b,IntPtr c,int hr,IntPtr item);
    void PreCopyItem(uint f,IntPtr a,IntPtr b,IntPtr c);
    void PostCopyItem(uint f,IntPtr a,IntPtr b,IntPtr c,int hr,IntPtr item);
    [PreserveSig]int PreDeleteItem(uint flags,IntPtr item);
    void PostDeleteItem(uint flags,IntPtr item,int hr,IntPtr created);
    void PreNewItem(uint f,IntPtr a,IntPtr b);
    void PostNewItem(uint f,IntPtr a,IntPtr b,IntPtr c,uint attrs,int hr,IntPtr item);
    void UpdateProgress(uint total,uint done);void ResetTimer();void PauseTimer();void ResumeTimer();
}
[ComVisible(true),ClassInterface(ClassInterfaceType.None)]
public sealed class Guard : ISink {
    readonly Selection target;
    internal string Reason="未收到回收站回执";
    internal bool Ok;
    internal Guard(Selection target){this.target=target;}
    public int PreDeleteItem(uint flags,IntPtr item){
        try{
            if((flags&0x80)==0)throw new IOException("系统不允许回收，已取消");
            Scan.Verify(target);
            return 0;
        }catch(Exception e){Reason=e.Message;return unchecked((int)0x80004004);}
    }
    public void PostDeleteItem(uint flags,IntPtr item,int hr,IntPtr created){
        Ok=(hr==0 || hr==0x00270008) && (flags&0x80)!=0 && created!=IntPtr.Zero;
        if(!Ok)Reason+=$" (0x{hr:X8}, flags {flags:X}, new {created!=IntPtr.Zero})";
    }
    public void StartOperations(){} public void FinishOperations(int hr){}
    public void PreRenameItem(uint f,IntPtr a,IntPtr b){} public void PostRenameItem(uint f,IntPtr a,IntPtr b,int hr,IntPtr i){}
    public void PreMoveItem(uint f,IntPtr a,IntPtr b,IntPtr c){} public void PostMoveItem(uint f,IntPtr a,IntPtr b,IntPtr c,int hr,IntPtr i){}
    public void PreCopyItem(uint f,IntPtr a,IntPtr b,IntPtr c){} public void PostCopyItem(uint f,IntPtr a,IntPtr b,IntPtr c,int hr,IntPtr i){}
    public void PreNewItem(uint f,IntPtr a,IntPtr b){} public void PostNewItem(uint f,IntPtr a,IntPtr b,IntPtr c,uint attrs,int hr,IntPtr i){}
    public void UpdateProgress(uint total,uint done){} public void ResetTimer(){} public void PauseTimer(){} public void ResumeTimer(){}
}
static class Recycle {
    [DllImport("shell32.dll",CharSet=CharSet.Unicode,PreserveSig=false)]
    static extern void SHCreateItemFromParsingName(string path,IntPtr ctx,in Guid iid,out IntPtr item);

    internal static void Send(Selection s){
        Scan.Verify(s);
        var op=(IFileOperation)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("3AD05575-8857-4850-9277-11B85BDB8E09"),true)!)!;
        IntPtr item=IntPtr.Zero;
        var sink=new Guard(s);
        try {
            // RECYCLEONDELETE | EARLYFAILURE | NO_CONNECTED_ELEMENTS | NOERRORUI | SILENT | NORECURSION | NOCONFIRMATION after UI approval
            op.SetOperationFlags(0x80000|0x100000|0x2000|0x400|4|0x1000|0x10);
            SHCreateItemFromParsingName(s.Path,IntPtr.Zero,new Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"),out item);
            op.DeleteItem(item,sink);
            op.PerformOperations();
            op.GetAnyOperationsAborted(out bool aborted);
            if(aborted || !sink.Ok || File.Exists(s.Path))throw new IOException(sink.Reason);
        } finally{
            if(item!=IntPtr.Zero) Marshal.Release(item);
            Marshal.FinalReleaseComObject(op);
        }
    }
    public static Task<(int Count,long Size,int Failed,string Message)> Run(Selection[] confirmed,CancellationToken ct,Action<string> report,string log){
        var source=new TaskCompletionSource<(int,long,int,string)>(TaskCreationOptions.RunContinuationsAsynchronously);
        Thread thread=new(()=>{
            try{
                int count=0,failed=0;long size=0;
                Directory.CreateDirectory(Path.GetDirectoryName(log)!);
                using var writer=new StreamWriter(log,true){AutoFlush=true};
                writer.WriteLine($"\n{DateTime.Now:yyyy-MM-dd HH:mm:ss}   确认 {confirmed.Length} 个文件");
                var timer=System.Diagnostics.Stopwatch.StartNew(); string last="";
                foreach(var group in confirmed.DistinctBy(s=>s.Path,StringComparer.OrdinalIgnoreCase).GroupBy(s=>s.Group)){
                    bool busy=group.Key.Rule.Running();
                    foreach(var s in group){
                        if(ct.IsCancellationRequested)break;
                        if(timer.ElapsedMilliseconds>120){report($"已回收 {count}   跳过 {failed}   ·   {s.Path}");timer.Restart();busy=group.Key.Rule.Running();}
                        writer.WriteLine("拟回收  "+s.Path);
                        try{
                            if(busy) throw new IOException("相关程序正在运行");
                            Send(s);
                        }catch(Exception e){last=e.Message;failed++;writer.WriteLine("跳过或未确认  "+last);continue;}
                        count++;size+=s.File.Size;writer.WriteLine("已回收  "+s.File.Size);
                    }
                    if(ct.IsCancellationRequested)break;
                }
                source.SetResult((count,size,failed,last));
            }catch(Exception ex){source.TrySetException(ex);}
        }){IsBackground=true};
        thread.SetApartmentState(ApartmentState.STA);thread.Start();return source.Task;
    }
}
