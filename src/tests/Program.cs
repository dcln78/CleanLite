using CleanLite;
internal class Program {
    [STAThread] static void Main(){
        string d=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"CleanLite","TestSamples",Guid.NewGuid().ToString("N"));
        d=Path.GetFullPath(d);
        Directory.CreateDirectory(d);
        string file=Path.Combine(d,"测试-"+Guid.NewGuid().ToString("N")+".tmp");
        File.WriteAllText(file,"CleanLite generated test only");
        File.SetLastWriteTimeUtc(file,DateTime.UtcNow.AddDays(-9));
        var rule=new Rule("sample",d,"cache",Risk.Safe,"","","temp");
        Selection Sample(){
            var f=NativeFile.Snapshot(file,d,"sample");return new(new(rule,f.Size,[f]),f);
        }
        var s=Sample();
        Scan.Verify(s);
        void Refuse(Selection example){
            try{Scan.Verify(example);}catch(Exception){return;} throw new Exception("Expected refusal");
        }
        using(var handle=File.Open(file,FileMode.Open,FileAccess.ReadWrite,FileShare.None))Refuse(s);
        File.AppendAllText(file," change");
        Refuse(s);
        Refuse(Sample());
        File.SetLastWriteTimeUtc(file,DateTime.UtcNow.AddDays(-9));
        Refuse(new Selection(new(rule with{Level=Risk.Locked},s.File.Size,[s.File]),s.File));
        if(new Guard(Sample()).PreDeleteItem(0,IntPtr.Zero)==0)throw new Exception("missing recycle flag");
        Console.WriteLine("PASS: lock, change, age, protected, recycle flag. Sample: "+file);
        Recycle.Send(Sample());
        Console.WriteLine("PASS: recycled only test file.");
    }
}
