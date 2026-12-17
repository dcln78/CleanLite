global using System.IO;
using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Windows.Media;
using static System.Environment;

namespace CleanLite;

enum Risk { Safe, Review, Locked }
record Rule(string Name, string Root, string Category, Risk Level, string Impact, string Processes="", string Kind="cache", int Days=7)
{
    public bool Running() {
        foreach(string n in Processes.Split('|',StringSplitOptions.RemoveEmptyEntries)){
            var ps=Process.GetProcessesByName(n);
            foreach(var p in ps)p.Dispose();
            if(ps.Length>0)return true;
        }
        return false;
    }
    public bool Accept(string path, long write) {
        if(Level==Risk.Locked || write > DateTime.UtcNow.AddDays(-Days).ToFileTimeUtc())return false;
        string name=Path.GetFileName(path);
        if(name!=name.TrimEnd(' ','.') || path.IndexOf(':',2)>=0)return false;
        return Kind switch {
            "exact"=> path.Equals(Root,StringComparison.Ordinal),
            "temp"=>Path.GetDirectoryName(path)==Root && (name.EndsWith(".tmp",StringComparison.OrdinalIgnoreCase)|| name.EndsWith(".dmp",StringComparison.OrdinalIgnoreCase)),
            "wechat"=> Regex.IsMatch(Path.GetRelativePath(Root,path),@"^(mm_|radium\\host_)\d{8}\.xlog$"),
            "log"=>name.EndsWith(".log",StringComparison.OrdinalIgnoreCase),
            "cache"=>true, _=>false
        };
    }
}
record FileCandidate(string Path,string Root,string RuleId,long Size,long LastWrite,long Creation,uint Volume,ulong FileId)
{
    public string Details => Display.Bytes(Size)+"    ·    "+DateTime.FromFileTime(LastWrite).ToString("yyyy-MM-dd HH:mm");
}
static class Display {
    public static string Bytes(long n) {
        string[] units=["B","KB","MB","GB","TB"]; int i=0;double v=n;
        while(v>=1024 && i<4){v/=1024;i++;}
        return $"{v:0.##} {units[i]}";
    }
}
class Item(Rule rule,long size,List<FileCandidate>? files=null)
{
    public Rule Rule {get;}=rule;
    public string Name=>Rule.Name;
    public string Path=>Rule.Root;
    public string Category=>Rule.Category;
    public string Info=>Rule.Impact;
    public List<FileCandidate> Files {get;}=files??[];
    public long Size {get;}=size;
    public string Amount=>Display.Bytes(Size);
    public string Label=>Rule.Level switch { Risk.Safe=>"低风险",Risk.Review=>"需确认",_=>"仅查看"};
    public bool Enabled=>Files.Count!=0 && Rule.Level!=Risk.Locked;
    public bool Picked {get;set;}
    public string Icon=>Category switch {"安装残留"=>"\uE7B8","开发缓存"=>"\uE943","AI 工具"=>"\uE945","旧日志"=>"\uE8A5","大文件"=>"\uE8A5","临时文件"=>"\uE74D","目录占用"=>"\uE8B7",_=>"\uE774"};
    public string Color=>Category switch {"安装残留"=>"#ED882E","AI 工具"=>"#8066ED","旧日志"=>"#139D83","开发缓存"=>"#3873E2","临时文件"=>"#457BC9","软件缓存"=>"#0C9DAB",_=>"#60799C"};
    public string Badge=>Rule.Level switch {Risk.Safe=>"#D6F6ED",Risk.Review=>"#FFEBCF",_=>"#E2E8F3"};
    public string Ink=>Rule.Level switch {Risk.Safe=>"#006049",Risk.Review=>"#864205",_=>"#40516C"};
}
record Selection(Item Group,FileCandidate File){
    public bool Picked {get;set;}=true;
    public string Path=>File.Path;
    public string Caption=>Group.Name+"    ·    "+File.Details;
    public string Impact=>Group.Info;
}
class Scan
{
    static string Home=>GetFolderPath(SpecialFolder.UserProfile);
    static string Local=>GetFolderPath(SpecialFolder.LocalApplicationData);
    static string Roam=>GetFolderPath(SpecialFolder.ApplicationData);
    static readonly string[] Personal=[GetFolderPath(SpecialFolder.DesktopDirectory),GetFolderPath(SpecialFolder.MyDocuments),
        GetFolderPath(SpecialFolder.MyPictures),GetFolderPath(SpecialFolder.MyMusic),GetFolderPath(SpecialFolder.MyVideos),Path.Combine(Home,"Downloads"),AppContext.BaseDirectory];
    public static bool Below(string path,string folder)=>!string.IsNullOrEmpty(folder) &&
        (path.Equals(folder,StringComparison.OrdinalIgnoreCase)||path.StartsWith(folder.TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase));
    public static void CheckPath(string path) {
        if(!Path.IsPathFullyQualified(path)||path.StartsWith(@"\\")||Path.GetFullPath(path)!=path)throw new IOException("不支持此路径");
        for(string? p=path;p!=null;p=Path.GetDirectoryName(p)){
            if(p!=p.TrimEnd(' ','.') || (File.GetAttributes(p)&(FileAttributes.ReparsePoint|FileAttributes.Offline))!=0)
                throw new IOException("已跳过链接、离线文件或异常路径");
        }
    }
    public static void Verify(Selection s){
        var f=s.File;var r=s.Group.Rule;
        if(!s.Group.Enabled||f.Root!=r.Root||f.RuleId!=r.Name||!Below(f.Path,r.Root)||!r.Accept(f.Path,f.LastWrite)||
            Personal.Any(p=>Below(f.Path,p)))throw new IOException("不在允许范围");
        CheckPath(f.Path);
        if(NativeFile.Snapshot(f.Path,r.Root,r.Name,true)!=f) throw new IOException("文件已变化，请重新扫描");
    }
    readonly HashSet<string> excluded;
    public Scan(IEnumerable<string>? exclusions=null){
        excluded=new(StringComparer.OrdinalIgnoreCase);
        foreach(var path in exclusions??[])
            if(!string.IsNullOrWhiteSpace(path))excluded.Add(Path.TrimEndingDirectorySeparator(path));
    }
    // Roots can start inside an ignored directory. Within a walk, ignored parents are never pushed.
    bool ExcludedRoot(string root)=>excluded.Any(p=>Below(root,p));
    string[] Folders(string folder,string pattern){
        if(ExcludedRoot(folder))return [];
        try{CheckPath(folder);return Directory.GetDirectories(folder,pattern);}catch{return [];}
    }
    IEnumerable<Rule> Rules(){
        const string cache="只处理超过 7 天的缓存。下次使用可能需要重新下载或编译。";
        const string setup="请确认安装或更新已经完成，且不再需要离线安装包。";
        const string logs="超过 7 天的日志。移除后会失去对应的故障排查记录。";
        foreach(var (name,dir,proc) in new[]{
            ("Chrome",@"Google\Chrome\User Data","chrome"),("Edge",@"Microsoft\Edge\User Data","msedge"),
            ("夸克",@"Quark\User Data","quark"),("Steam",@"Steam\htmlcache","steam|steamwebhelper")})
            foreach(var profile in Folders(Path.Combine(Local,dir),"*").Where(p=>Regex.IsMatch(Path.GetFileName(p),@"^(Default|Profile \d+)$")))
                foreach(string sub in new[]{"Cache","Code Cache","GPUCache"})
                    yield return new(name+" · "+sub,Path.Combine(profile,sub),"软件缓存",Risk.Safe,cache,proc);
        foreach(var (name,dir,process) in new[]{
            ("npm · 内容缓存",@"npm-cache\_cacache\content-v2","node"),("pip · HTTP 缓存",@"pip\cache\http-v2","python|pip"),
            ("DirectX · 着色器","D3DSCache",""),("NVIDIA · DXCache",@"NVIDIA\DXCache",""),("NVIDIA · GLCache",@"NVIDIA\GLCache","")})
            yield return new(name,Path.Combine(Local,dir),name.StartsWith("npm")||name.StartsWith("pip")?"开发缓存":"软件缓存",Risk.Safe,cache,process);
        foreach(var (name,dir,process) in new[]{("NVIDIA",@"NVIDIA\ComputeCache",""),("VS Code",@"Code\Cache","Code"),("百度网盘",@"baidunetdisk\Cache","BaiduNetdisk"),("OpenCode",@"ai.opencode.desktop\Cache","OpenCode")})
            yield return new(name+" · 缓存",Path.Combine(Roam,dir),name=="VS Code"?"开发缓存":"软件缓存",Risk.Safe,cache,process);
        yield return new("微信 · 旧诊断日志",Path.Combine(Roam,@"Tencent\xwechat\log"),"旧日志",Risk.Safe,logs,"Weixin|WeChat","wechat");
        foreach(string p in Folders(Path.Combine(Local,"JetBrains"),"*")){
            yield return new(Path.GetFileName(p)+" · 日志",Path.Combine(p,"log"),"旧日志",Risk.Safe,logs,"idea64|pycharm64","log");
            yield return new(Path.GetFileName(p)+" · 索引",Path.Combine(p,"index"),"开发缓存",Risk.Locked,"建议在 IDE 中管理索引和缓存。");
        }
        string temp=Path.Combine(Local,"Temp");
        yield return new("Temp · 旧临时文件",temp,"临时文件",Risk.Review,"仅含顶层超过 7 天的 .tmp 和 .dmp 文件。请先确认无需恢复。","","temp");
        foreach(var (name,category,dir,info) in new[]{
            ("WorkBuddy · 工作区","AI 工具",Path.Combine(Home,@".workbuddy\workspace"),"包含会话与工作数据，请在软件内管理。"),
            ("Strata · 运行组件","AI 工具",Path.Combine(Local,@"Strata\components"),"运行时依赖，建议通过程序管理。"),
            ("Codex · 会话","AI 工具",Path.Combine(Home,@".codex\sessions"),"本地会话数据，保留此目录。"),
            ("Ollama · 模型","AI 工具",Path.Combine(Home,@".ollama\models"),"请使用模型管理工具处理。"),
            ("uv · 包缓存","开发缓存",Path.Combine(Local,@"uv\cache"),"请使用 uv 自身的缓存管理功能。"),
            ("pnpm · 包存储","开发缓存",Path.Combine(Local,@"pnpm\store"),"可能包含共享依赖，使用 pnpm 管理。"),
            ("Playwright · 浏览器","开发缓存",Path.Combine(Local,"ms-playwright"),"自动化项目可能需要这些运行时。")})
            yield return new(name,dir,category,Risk.Locked,info);
        foreach(string dir in Folders(temp,"_MEI*").Where(p=>Regex.IsMatch(Path.GetFileName(p),@"^_MEI\d+$")))
            yield return new("临时解压 · "+Path.GetFileName(dir),dir,"临时文件",Risk.Review,"只列出超过 7 天的文件。确认程序已完全退出。");
        foreach(var (name,file,proc) in new[]{
            ("ApkStart · 运行环境",Path.Combine(Roam,@"ApkStart\runtime\_tmp\runtime-pack.zip"),"ApkStart"),
            ("ApkStart · 安装包",Path.Combine(Roam,@"ApkStart\update\0.5.0-fix\ApkStart-0.5.0-Setup.exe"),"ApkStart"),
            ("Ghidra · 压缩包",Path.Combine(Home,@"Tools\ghidra.zip"),""),
            ("WorkBuddy · 未完成模型",Path.Combine(Home,@".workbuddy\local-models\files\local_model.gguf.partial"),"WorkBuddy")})
            yield return new(name,file,name.StartsWith("WorkBuddy")?"AI 工具":"安装残留",Risk.Review,
                file.EndsWith(".partial")?"移除后无法续传，请确认已取消下载。":setup,proc,"exact",1);
        foreach(string dir in Folders(Local,"*-updater")){
            string app=Path.GetFileName(dir)[..^8];
            yield return new(app+" · 安装包",Path.Combine(dir,"installer.exe"),"安装残留",Risk.Review,setup,app,"exact",1);
        }
    }

    public int Skipped;
    public long Count;
    public bool Limited;
    public readonly ManualResetEventSlim Gate=new(true);
    const int Max=50000;
    int candidates;
    readonly Stopwatch watch=Stopwatch.StartNew();
    public Action<string>? Progress {get;set;}
    IEnumerable<FileInfo> Walk(string root,CancellationToken ct,bool recurse=true,bool stream=false){
        var dirs=new Stack<string>();dirs.Push(root);
        // Walk the current profile first when starting from its drive. This only
        // changes traversal order; a link or excluded system directory is never added.
        string home=stream?Home:"";
        while(dirs.TryPop(out string? d)){
            ct.ThrowIfCancellationRequested(); Gate.Wait(ct);
            if(watch.ElapsedMilliseconds>130){Progress?.Invoke($"{Count:N0} 个文件  ·  {d}");watch.Restart();}
            IEnumerator<FileSystemInfo> entries;
            try {entries=new DirectoryInfo(d).EnumerateFileSystemInfos().GetEnumerator();}
            catch(Exception e) when(e is IOException or UnauthorizedAccessException){Skipped++;continue;}
            string? preferred=null;
            using var cursor=entries;
            while(true){
                ct.ThrowIfCancellationRequested();
                if(!Gate.IsSet)Gate.Wait(ct);
                FileSystemInfo i;
                try {if(!cursor.MoveNext())break; i=cursor.Current;}
                catch(Exception e) when(e is IOException or UnauthorizedAccessException){Skipped++;break;}
                if(stream && watch.ElapsedMilliseconds>130){Progress?.Invoke($"{Count:N0} 个文件  ·  {d}");watch.Restart();}
                if(excluded.Count>0 && excluded.Contains(i.FullName))continue;
                if((i.Attributes&(FileAttributes.ReparsePoint|FileAttributes.Offline))!=0){Skipped++;continue;}
                if(i is DirectoryInfo) {
                    if(!recurse || i.Name.Equals("$Recycle.Bin",StringComparison.OrdinalIgnoreCase) ||
                       i.Name.Equals("System Volume Information",StringComparison.OrdinalIgnoreCase))continue;
                    if(stream && Below(home,i.FullName))preferred=i.FullName;
                    else dirs.Push(i.FullName);
                } else if(i is FileInfo fi){Count++;yield return fi;}
            }
            if(preferred!=null)dirs.Push(preferred);
        }
    }
    public List<Item> Quick(CancellationToken ct)=>Quick(ct,Rules());
    internal List<Item> Quick(CancellationToken ct,IEnumerable<Rule> rules){
        var results=new List<Item>();
        foreach(var rule in rules){
            ct.ThrowIfCancellationRequested();
            try{
                var root=rule.Root;
                if(ExcludedRoot(root))continue;
                if(!Directory.Exists(root)&&!File.Exists(root))continue;
                CheckPath(root);
                var files=new List<FileCandidate>(); long bytes=0;
                IEnumerable<FileInfo> source=rule.Kind=="exact"?[new FileInfo(root)]:Walk(root,ct,rule.Kind!="temp");
                foreach(var f in source){
                    ct.ThrowIfCancellationRequested();
                    try{
                        if(rule.Level==Risk.Locked){bytes+=f.Length;continue;}
                        if(f.Length==0||!rule.Accept(f.FullName,f.LastWriteTimeUtc.ToFileTimeUtc())||Personal.Any(p=>Below(f.FullName,p))) continue;
                        if(candidates>=Max){Limited=true;break;}
                        var snap=NativeFile.Snapshot(f.FullName,root,rule.Name);
                        if(!rule.Accept(snap.Path,snap.LastWrite)) continue;
                        files.Add(snap);bytes+=snap.Size;candidates++;
                    }catch(Exception e) when(e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception){Skipped++;}
                }
                if(bytes==0)continue;
                if(files.Count>0 && rule.Running())
                    results.Add(new(rule with {Level=Risk.Locked,Impact="相关程序正在运行，请退出后重新扫描。"},bytes));
                else results.Add(new(rule,bytes,files));
            }catch(Exception e) when(e is not OperationCanceledException){Skipped++;}
        }
        return results;
    }
    // Large files go directly to the consumer. Directory totals are valid only on completion.
    public List<Item> Deep(string root,long threshold,CancellationToken ct,Action<Item> found){
        if(ExcludedRoot(root))return [];
        CheckPath(root);
        int hits=0;
        var totals=new Dictionary<string,long>();
        const string view="深度扫描仅统计占用。请打开位置核对用途，不参与自动或手动批量清理。";
        foreach(var f in Walk(root,ct,stream:true)){
            long bytes;
            try{bytes=f.Length;}catch{Skipped++;continue;}
            var name=Path.GetRelativePath(root,f.FullName);
            int split=name.IndexOf('\\');
            if(split>0){string first=name[..split];totals[first]=totals.GetValueOrDefault(first)+bytes;}
            if(bytes<threshold)continue;
            if(hits>=10000){Limited=true;continue;}
            found(new(new(f.Name,f.FullName,"大文件",Risk.Locked,view),bytes));
            hits++;
        }
        var results=new List<Item>();
        foreach(var pair in totals.Where(t=>t.Value>0))
            results.Add(new(new(pair.Key,Path.Combine(root,pair.Key),"目录占用",Risk.Locked,"仅统计可访问的文件，可能包含硬链接。"),pair.Value));
        return results;
    }
}
