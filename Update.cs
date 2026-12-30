using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using D=System.Collections.Generic.Dictionary<string,object>;

public partial class CalendarWindow {
    DateTime nextUpdate=DateTime.UtcNow.AddSeconds(30);
    bool checkingUpdate;
    string installer, expectedHash;
    bool AutoUpdate { get { return AppPaths.Packaged && AppPaths.InstanceSuffix=="" && !B(prefs,"disable_updates"); } }
    const string Releases="https://github.com/kieranoh/daydesk/releases/download/";
    static string UpdateUrl(D release,Version current,out string digest) {
        digest=null;
        string tag=S(release,"tag_name");
        if(B(release,"draft") || B(release,"prerelease") || !Regex.IsMatch(tag,@"\Av[0-9]{1,5}\.[0-9]{1,5}\.[0-9]{1,5}\z")) return null;
        var version=new Version(tag.Substring(1));
        if(version<=current) return null;
        string name="Daydesk-Setup-"+version+"-x64.exe";
        var asset=A(release,"assets").Cast<D>().SingleOrDefault(a=>S(a,"name")==name);
        if(asset==null || !Regex.IsMatch(S(asset,"digest"),@"\Asha256:[a-f0-9]{64}\z")) return null;
        digest=S(asset,"digest").Substring(7);
        return Releases+tag+"/"+name;
    }
    static bool Verified(string file,string hash) {
        using(var sha=SHA256.Create()) using(var stream=File.OpenRead(file))
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","").ToLowerInvariant()==hash;
    }
    async void CheckUpdate() {
        if(!AutoUpdate || closing || checkingUpdate) return;
        if(installer!=null) { InstallWhenIdle(); return; }
        if(DateTime.UtcNow<nextUpdate) return;
        checkingUpdate=true;
        nextUpdate=DateTime.UtcNow.AddHours(6);
        string file=null;
        try {
            var current=new Version(S(Json.Deserialize<D>(File.ReadAllText(Path.Combine(Root,"standalone.json"))),"version"));
            using(var http=new HttpClient { Timeout=TimeSpan.FromMinutes(5), MaxResponseContentBufferSize=160*1024*1024 }) {
                http.DefaultRequestHeaders.UserAgent.ParseAdd("Daydesk/"+current);
                var release=Json.Deserialize<D>(await http.GetStringAsync("https://api.github.com/repos/kieranoh/daydesk/releases/latest"));
                string hash; string url=UpdateUrl(release,current,out hash);
                if(url==null || !AutoUpdate || closing) return;
                string folder=Path.Combine(AppPaths.DataRoot,"updates");
                Directory.CreateDirectory(folder);
                file=Path.Combine(folder,Guid.NewGuid().ToString("N")+".exe");
                using(var response=await http.GetAsync(url)) {
                    response.EnsureSuccessStatusCode();
                    if(response.RequestMessage.RequestUri.Scheme!="https") return;
                    using(var output=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None,81920,true))
                        await response.Content.CopyToAsync(output);
                }
                if(!await Task.Run(()=>Verified(file,hash)) || !AutoUpdate || closing) return;
                installer=file; expectedHash=hash; file=null;
                InstallWhenIdle();
            }
        } catch { nextUpdate=DateTime.UtcNow.AddHours(1); }
        finally { checkingUpdate=false; if(file!=null) try { File.Delete(file); } catch {} }
    }
    void InstallWhenIdle() {
        if(todoPanel.Reading || todoPanel.HasInlineEditor || !CanClose() || settings!=null || OwnedWindows.Count!=0 || IsActive || !IsEnabled || !Save()) return;
        try {
            var start=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe"),
                "-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \""+Path.Combine(Root,"update.ps1")+"\" "+Process.GetCurrentProcess().Id+" \""+installer+"\" "+expectedHash) {
                UseShellExecute=false, CreateNoWindow=true, WindowStyle=ProcessWindowStyle.Hidden, WorkingDirectory=AppPaths.DataRoot
            };
            using(var helper=Process.Start(start)) { installer=null; Close(); }
        } catch { status.Text="자동 업데이트를 시작하지 못했습니다."; }
    }
    void UpdateTests() {
        string digest,hash=new string('a',64);
        var asset=new D { {"name","Daydesk-Setup-1.10.0-x64.exe"},{"digest","sha256:"+hash},{"browser_download_url","https://example.invalid/untrusted"} };
        var release=new D { {"tag_name","v1.10.0"},{"assets",new[]{asset}} };
        Check(UpdateUrl(release,new Version("1.9.0"),out digest)==Releases+"v1.10.0/"+asset["name"] && digest==hash,"Invalid update target");
        Check(UpdateUrl(release,new Version("1.10.0"),out digest)==null,"Same version accepted");
        release["prerelease"]=true; Check(UpdateUrl(release,new Version("1.0.0"),out digest)==null,"Preview accepted");
        release["prerelease"]=false; asset.Remove("digest");
        Check(UpdateUrl(release,new Version("1.0.0"),out digest)==null && !Verified(SettingsFile,hash),"Unverified update accepted");
    }
}
