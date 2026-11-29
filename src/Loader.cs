using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

namespace GomodereLoader {
 public sealed class Settings {
  public string GamePath { get; set; }
  public bool AutoRunCsgo { get; set; }
  public bool UpdateBeforeLoad { get; set; }
  public Settings() { GamePath=""; AutoRunCsgo=true; UpdateBeforeLoad=true; }
 }
 public sealed class Asset { public string name {get;set;} public string browser_download_url {get;set;} public long size {get;set;} }
 public sealed class Release { public string tag_name {get;set;} public string body {get;set;} public Asset[] assets {get;set;} }
 internal static class Core {
  internal const string DllName="gomodere.dll", ProcessName="csgo", InjectorName="c.exe";
  internal const string ReleaseApi="https://api.github.com/repos/elliotlarpson/gomodere/releases/tags/nightly";
  internal const string AssetPrefix="https://github.com/elliotlarpson/gomodere/releases/download/";
  internal const string InjectorSha="039a8073a94ff5c2104bac2087e62576f2fc69ef57430e53f8f998a8d4173fd6";
  internal static readonly string Data=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"GomodereLoader");
  internal static string Sha(string path) { using(var h=SHA256.Create())using(var f=File.OpenRead(path))return BitConverter.ToString(h.ComputeHash(f)).Replace("-","").ToLowerInvariant(); }
  internal static bool IsX86(string path) {
   try { using(var f=File.OpenRead(path))using(var r=new BinaryReader(f)) {
    if(f.Length<128 || r.ReadUInt16()!=0x5a4d)return false;f.Position=0x3c;int p=r.ReadInt32();
    if(p<64 || p>f.Length-24)return false;f.Position=p;return r.ReadUInt32()==0x4550 && r.ReadUInt16()==0x14c;
   }}catch{return false;}
  }
  internal static string ParseHash(string text) {
   var m=Regex.Match(text.Trim(),@"\A([a-fA-F0-9]{64})(?:\s+\*?gomodere\.dll)?\s*\z");
   if(!m.Success)throw new InvalidDataException("Некорректный файл SHA-256 из Release.");return m.Groups[1].Value.ToLowerInvariant();
  }
  internal static Asset FindAsset(Release release,string name) {
   var a=(release.assets??new Asset[0]).SingleOrDefault(x=>x.name==name);
   if(a==null || !a.browser_download_url.StartsWith(AssetPrefix,StringComparison.Ordinal))throw new InvalidDataException("В Release нет ожидаемого файла: "+name);
   return a;
  }
  internal static string FindGame() {
   foreach(var p in Process.GetProcessesByName(ProcessName))using(p)try { if(p.MainModule!=null && File.Exists(p.MainModule.FileName))return p.MainModule.FileName; }catch{}
   var libraries=new List<string>();
   using(var k=Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam")) {
    var steam=k==null ? null : k.GetValue("SteamPath") as string;
    if(!String.IsNullOrEmpty(steam))libraries.Add(steam);
   }
   foreach(var home in libraries.ToArray()) {
    var vdf=Path.Combine(home,"steamapps","libraryfolders.vdf");
    if(File.Exists(vdf))try { foreach(Match m in Regex.Matches(File.ReadAllText(vdf),"\"path\"\\s+\"([^\"]+)\""))libraries.Add(m.Groups[1].Value.Replace(@"\\",@"\")); }catch{}
   }
   foreach(var home in libraries.Distinct()) {
    var path=Path.Combine(home,"steamapps","common","Counter-Strike Global Offensive","csgo.exe");
    if(File.Exists(path) && IsX86(path))return path;
   }
   return "";
  }
  internal static Settings ReadSettings() {
   try { var p=Path.Combine(Data,"settings.json");if(File.Exists(p))return new JavaScriptSerializer().Deserialize<Settings>(File.ReadAllText(p))??new Settings(); }catch{}
   return new Settings();
  }
  internal static void SaveSettings(Settings s) {
   Directory.CreateDirectory(Data);File.WriteAllText(Path.Combine(Data,"settings.json"),new JavaScriptSerializer().Serialize(s),Encoding.UTF8);
  }
  internal static void SelfTest() {
   if(ParseHash(new string('a',64)+"  gomodere.dll")!=new string('a',64))throw new Exception("hash parse");
   bool rejected=false;try{ParseHash("bad");}catch(InvalidDataException){rejected=true;}if(!rejected)throw new Exception("bad hash accepted");
   rejected=false;try{FindAsset(new Release{assets=new[]{new Asset{name=DllName,browser_download_url="https://example.org/gomodere.dll"}}},DllName);}catch(InvalidDataException){rejected=true;}if(!rejected)throw new Exception("bad source accepted");
   var json=new JavaScriptSerializer();var round=json.Deserialize<Settings>(json.Serialize(new Settings{AutoRunCsgo=false,GamePath=@"C:\test folder\csgo.exe"}));
   if(round.AutoRunCsgo || round.GamePath!=@"C:\test folder\csgo.exe")throw new Exception("settings");
   var injector=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,InjectorName);
   if(!IsX86(injector) || Sha(injector)!=InjectorSha)throw new Exception("injector integrity");
   Console.WriteLine("PASS: settings, release source restrictions, hash parsing, bundled injector identity and x86 format");
  }
 }
 internal sealed class MainForm : Form {
  readonly Settings settings=Core.ReadSettings();
  readonly TextBox gamePath=new TextBox(), log=new TextBox();
  readonly CheckBox autoRun=new CheckBox(), autoUpdate=new CheckBox();
  readonly Label status=new Label(); readonly ProgressBar progress=new ProgressBar();
  readonly Button browse=new Button(),update=new Button(),launch=new Button(),load=new Button();
  readonly CancellationTokenSource stop=new CancellationTokenSource();
  readonly HttpClient http=new HttpClient(); bool busy;
  public MainForm() {
   Text="Gomodere Loader";ClientSize=new Size(790,510);MinimumSize=MaximumSize=Size;StartPosition=FormStartPosition.CenterScreen;
   BackColor=Color.FromArgb(18,19,25);ForeColor=Color.FromArgb(230,230,240);Font=new Font("Segoe UI",10);FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;
   var title=new Label{Text="GOMODERE",Font=new Font("Segoe UI",25,FontStyle.Bold),ForeColor=Color.FromArgb(151,117,255),AutoSize=true,Location=new Point(26,20)};Controls.Add(title);
   Controls.Add(new Label{Text="CS:GO Legacy  /  Windows x86",AutoSize=true,ForeColor=Color.Silver,Location=new Point(29,73)});
   Controls.Add(new Label{Text="Путь к csgo.exe",AutoSize=true,Location=new Point(28,121)});
   gamePath.SetBounds(28,147,625,28);gamePath.Text=settings.GamePath??"";gamePath.BackColor=Color.FromArgb(31,33,42);gamePath.ForeColor=ForeColor;Controls.Add(gamePath);
   MakeButton(browse,"Выбрать",665,145,96,32);browse.Click+=(s,e)=>SelectGame();
   autoRun.Text="Auto run CS:GO при загрузке DLL";autoRun.SetBounds(28,193,380,28);autoRun.Checked=settings.AutoRunCsgo;Controls.Add(autoRun);
   autoUpdate.Text="Проверять обновление DLL перед загрузкой";autoUpdate.SetBounds(28,226,500,28);autoUpdate.Checked=settings.UpdateBeforeLoad;Controls.Add(autoUpdate);
   MakeButton(update,"Обновить DLL",28,280,220,42);MakeButton(launch,"Запустить CS:GO",270,280,220,42);MakeButton(load,"Загрузить gomodere.dll",512,280,249,42);load.BackColor=Color.FromArgb(105,70,210);
   status.SetBounds(28,340,733,24);status.Text="Готов. Игра и инжектор запускаются только кнопками.";Controls.Add(status);
   progress.SetBounds(28,371,733,8);Controls.Add(progress);
   log.SetBounds(28,397,733,88);log.Multiline=true;log.ReadOnly=true;log.ScrollBars=ScrollBars.Vertical;log.BackColor=Color.FromArgb(11,12,17);log.ForeColor=Color.FromArgb(171,179,198);log.Font=new Font("Consolas",9);Controls.Add(log);
   http.DefaultRequestHeaders.UserAgent.ParseAdd("GomodereLoader/1.0");http.Timeout=TimeSpan.FromMinutes(5);
   update.Click+=async(s,e)=>await Run(async()=>await UpdateDll(stop.Token));
   launch.Click+=async(s,e)=>await Run(async()=>{StartGame();await Task.Delay(1);});
   load.Click+=async(s,e)=>await Run(async()=>await InjectAsync(stop.Token));
   Shown+=(s,e)=>{if(String.IsNullOrEmpty(gamePath.Text))gamePath.Text=Core.FindGame();};
   FormClosing+=(s,e)=>{if(busy){e.Cancel=true;status.Text="Дождитесь завершения текущей операции.";return;}Persist();stop.Cancel();http.Dispose();};
  }
  void MakeButton(Button b,string text,int x,int y,int w,int h){b.Text=text;b.SetBounds(x,y,w,h);b.FlatStyle=FlatStyle.Flat;b.FlatAppearance.BorderColor=Color.FromArgb(65,60,85);b.BackColor=Color.FromArgb(38,36,51);b.ForeColor=ForeColor;Controls.Add(b);}
  void Persist(){settings.GamePath=gamePath.Text.Trim().Trim('"');settings.AutoRunCsgo=autoRun.Checked;settings.UpdateBeforeLoad=autoUpdate.Checked;Core.SaveSettings(settings);}
  void Note(string message){status.Text=message;log.AppendText(DateTime.Now.ToString("HH:mm:ss")+"  "+message+Environment.NewLine);}
  async Task Run(Func<Task> action){if(busy)return;busy=true;foreach(var b in new[]{browse,update,launch,load})b.Enabled=false;try{Persist();await action();}catch(Exception ex){Note("Ошибка: "+ex.Message);MessageBox.Show(this,ex.Message,"Gomodere",MessageBoxButtons.OK,MessageBoxIcon.Error);}finally{busy=false;foreach(var b in new[]{browse,update,launch,load})b.Enabled=true;}}
  bool SelectGame(){using(var picker=new OpenFileDialog{Filter="CS:GO Legacy|csgo.exe",CheckFileExists=true,Title="Выбрать csgo.exe"}){if(picker.ShowDialog(this)!=DialogResult.OK)return false;gamePath.Text=picker.FileName;return true;}}
  void StartGame(){
   if(Process.GetProcessesByName(Core.ProcessName).Length>0){Note("CS:GO уже запущена.");return;}
   var path=gamePath.Text.Trim().Trim('"');if(!File.Exists(path)){if(!SelectGame())throw new InvalidOperationException("Выберите путь к csgo.exe.");path=gamePath.Text;}
   if(!String.Equals(Path.GetFileName(path),"csgo.exe",StringComparison.OrdinalIgnoreCase)||!Core.IsX86(path))throw new InvalidDataException("Нужен 32-битный csgo.exe (CS:GO Legacy).");
   Persist();Process.Start(new ProcessStartInfo(path,"-steam"){WorkingDirectory=Path.GetDirectoryName(path),UseShellExecute=true});Note("CS:GO запущена.");
  }
  async Task UpdateDll(CancellationToken ct){
   Note("Проверка Release gomodere/nightly...");progress.Value=0;
   var release=new JavaScriptSerializer().Deserialize<Release>(await http.GetStringAsync(Core.ReleaseApi));
   var dllAsset=Core.FindAsset(release,Core.DllName);var hashAsset=Core.FindAsset(release,Core.DllName+".sha256");
   if(dllAsset.size<128 || dllAsset.size>64*1024*1024 || hashAsset.size>4096)throw new InvalidDataException("Некорректный размер Release.");
   var hash=Core.ParseHash(await http.GetStringAsync(hashAsset.browser_download_url));
   Directory.CreateDirectory(Core.Data);var path=Path.Combine(Core.Data,Core.DllName);
   if(File.Exists(path) && await Task.Run(()=>Core.Sha(path)==hash && Core.IsX86(path))){File.WriteAllText(path+".sha256",hash);progress.Value=100;Note("DLL уже актуальна, SHA-256 совпадает.");return;}
   var temp=Path.Combine(Core.Data,Guid.NewGuid().ToString("N")+".download");long total=0;
   try{
    using(var response=await http.GetAsync(dllAsset.browser_download_url,HttpCompletionOption.ResponseHeadersRead,ct)){
     response.EnsureSuccessStatusCode();using(var stream=await response.Content.ReadAsStreamAsync())using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None,16384,true)){
      var buffer=new byte[16384];int got;while((got=await stream.ReadAsync(buffer,0,buffer.Length,ct))>0){total+=got;if(total>64*1024*1024)throw new InvalidDataException("Файл превышает лимит размера.");await output.WriteAsync(buffer,0,got,ct);progress.Value=(int)Math.Min(99,total*100/Math.Max(1,dllAsset.size));}
     }
    }
    if(total!=dllAsset.size || await Task.Run(()=>Core.Sha(temp)!=hash || !Core.IsX86(temp)))throw new InvalidDataException("Проверка SHA-256 или формата DLL не пройдена.");
    if(File.Exists(path))File.Replace(temp,path,path+".previous");else File.Move(temp,path);
    File.WriteAllText(path+".sha256",hash);progress.Value=100;Note("gomodere.dll обновлена и проверена.");
   }finally{if(File.Exists(temp))File.Delete(temp);}
  }
  async Task<Process> WaitForGame(CancellationToken ct){
   var deadline=DateTime.UtcNow.AddSeconds(120);Note("Ожидание csgo.exe и игровых модулей...");
   while(DateTime.UtcNow<deadline){ct.ThrowIfCancellationRequested();foreach(var p in Process.GetProcessesByName(Core.ProcessName)){
    bool ready=false;try{ready=p.Modules.Cast<ProcessModule>().Any(m=>String.Equals(m.ModuleName,"client.dll",StringComparison.OrdinalIgnoreCase)) && p.Modules.Cast<ProcessModule>().Any(m=>String.Equals(m.ModuleName,"engine.dll",StringComparison.OrdinalIgnoreCase));}catch(System.ComponentModel.Win32Exception){p.Dispose();throw new InvalidOperationException("Нет доступа к процессу CS:GO. Проверьте, что игра и лоадер запущены с одинаковыми правами.");}catch(InvalidOperationException){}
    if(ready)return p;p.Dispose();
   }await Task.Delay(500,ct);}throw new TimeoutException("CS:GO не готова за 120 секунд. Запустите игру и повторите.");
  }
  async Task InjectAsync(CancellationToken ct){
   if(autoUpdate.Checked || !File.Exists(Path.Combine(Core.Data,Core.DllName)))await UpdateDll(ct);
   var dll=Path.Combine(Core.Data,Core.DllName);
   if(!File.Exists(dll+".sha256") || Core.Sha(dll)!=Core.ParseHash(File.ReadAllText(dll+".sha256")))throw new InvalidDataException("Проверка кешированной DLL не пройдена. Обновите DLL.");
   if(!Core.IsX86(dll))throw new InvalidDataException("gomodere.dll отсутствует или имеет неверный формат.");
   if(Process.GetProcessesByName(Core.ProcessName).Length==0){if(autoRun.Checked)StartGame();else throw new InvalidOperationException("Запустите CS:GO вручную или включите Auto run CS:GO.");}
   using(var game=await WaitForGame(ct)){
    if(game.Modules.Cast<ProcessModule>().Any(m=>String.Equals(m.ModuleName,Core.DllName,StringComparison.OrdinalIgnoreCase)))throw new InvalidOperationException("gomodere.dll уже загружена в эту CS:GO.");
    var injector=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,Core.InjectorName);
    if(!File.Exists(injector)||Core.Sha(injector)!=Core.InjectorSha)throw new InvalidDataException("c.exe отсутствует или не совпадает с поставляемым инжектором.");
    Note("Загрузка gomodere.dll в csgo.exe...");
    var info=new ProcessStartInfo(injector){WorkingDirectory=Core.Data,UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true};
    using(var process=Process.Start(info)){
     var output=process.StandardOutput.ReadToEndAsync();var error=process.StandardError.ReadToEndAsync();
     process.StandardInput.WriteLine("csgo.exe");process.StandardInput.WriteLine(Core.DllName);process.StandardInput.Close();
     if(!await Task.Run(()=>process.WaitForExit(30000))){try{process.Kill();}catch{}throw new TimeoutException("Инжектор не завершился за 30 секунд.");}
     var text=(await output)+Environment.NewLine+(await error);log.AppendText(text+Environment.NewLine);
     if(process.ExitCode!=0 || text.IndexOf("Successfully injected!",StringComparison.OrdinalIgnoreCase)<0)throw new InvalidOperationException("Инжектор не подтвердил загрузку. Подробности в журнале.");
     Note("gomodere.dll загружена в CS:GO.");
    }
   }
  }
 }
 internal static class Program {
  [STAThread] static int Main(string[] args){
   ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
   try {if(args.Length==1&&args[0]=="--self-test"){Core.SelfTest();return 0;}Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);Application.Run(new MainForm());return 0;}
   catch(Exception ex){if(args.Length>0){Console.Error.WriteLine(ex);return 1;}MessageBox.Show(ex.Message,"Gomodere Loader");return 1;}
  }
 }
}
