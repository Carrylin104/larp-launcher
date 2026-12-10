using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
namespace LarpLauncher {
 internal sealed class DirectoryDownloadItem {
    internal readonly string Tag, Name, SaveName, Hash;
    internal readonly Uri Url;
    internal readonly long Size;
    internal readonly bool IsSourceArchive, IsWindowsRuntime;
    internal readonly ReleasePackage VerifiedPackage;
    internal readonly int Priority;
    internal DirectoryDownloadItem(string tag, string name, string saveName, string hash, Uri url, long size, bool isSourceArchive, bool isWindowsRuntime, int priority, ReleasePackage verifiedPackage = null) {
      Tag = tag; Name = name; SaveName = saveName; Hash = hash ?? ""; Url = url; Size = size;
      IsSourceArchive = isSourceArchive; IsWindowsRuntime = isWindowsRuntime; Priority = priority;
      VerifiedPackage = verifiedPackage;
    }
    public override string ToString() {
      if (IsSourceArchive) return EditorField.L("源码归档 (ZIP)", "Source archive (ZIP)") + "  ·  " + SaveName;
      string sizeText = Size >= 1048576 ? (Size / 1048576d).ToString("0.0", CultureInfo.InvariantCulture) + " MB" :
        Math.Max(1d, Size / 1024d).ToString("0.#", CultureInfo.InvariantCulture) + " KB";
      return Name + "  ·  " + sizeText + (Hash.Length == 64 ? "  ·  SHA-256" : "");
    }
 }
 internal sealed class OfficialRow {
    internal string Tag, Published, Platforms; internal bool Preview,TagOnly,Nvidia,Amd; internal OfficialRelease Install;
    internal DirectoryDownloadItem[] Downloads;
    internal string Channel{get{return TagOnly?UiText.T("仅标签"):Preview?UiText.T("预发布"):UiText.T("正式发布");}}
    public override string ToString(){return Tag+"  ·  "+Channel;}
 }
 internal sealed class InventorySnapshot {
   internal OfficialRow[] Rows;internal OfficialRow Latest;internal DateTimeOffset CheckedAt;
   internal string Compare(string id,bool manual){
     string who=manual?UiText.T("手动对照 ")+id+UiText.T("（不是本机检测）"):UiText.T("已核验本机 ")+id;
     if(Latest==null)return UiText.T("官方未指定最新稳定版。");
     if(String.IsNullOrEmpty(id))return UiText.T("本机版本未核验；官方最新稳定版 ")+Latest.Tag+UiText.T("。可手动选旧版对照。");
     if(id==Latest.Tag)return who+UiText.T("：与官方最新稳定版一致。");
     var r=Rows.FirstOrDefault(x=>x.Tag==id);if(r!=null&&r.TagOnly)who+=UiText.T("（仅源码标签，只比较版本号）");var a=InventoryCatalog.Core(id);var b=InventoryCatalog.Core(Latest.Tag);
     if(r==null||a==null||b==null||(!r.Nvidia&&(!r.TagOnly||!InventoryCatalog.IsBaseTag(id)))||!Latest.Nvidia)return who+UiText.T("：不能直接跨平台、分支或标签比较；官方最新稳定版 ")+Latest.Tag+"。";
     int c=a.CompareTo(b);
     if(c<0)return who+UiText.T("：官方稳定版 ")+Latest.Tag+UiText.T(" 的版本号较高。");
     if(c>0)return who+UiText.T("：其版本号高于官方稳定版 ")+Latest.Tag+UiText.T("，不能把稳定版视为升级。");
     return who+UiText.T("：与 ")+Latest.Tag+UiText.T(" 的基础版本号相同，发布渠道或标签不同。");
   }
 }
 internal sealed class InventoryPage {internal string Json,Link;internal InventoryPage(string s,string l=null){Json=s;Link=l;}}
 internal static class InventoryCatalog {
  internal const string Repo="https://api.github.com/repos/larpcity/larp/";
  internal const int PageSize=30, Limit=8*1024*1024;
  static readonly Regex BaseTag=new Regex(@"^v([0-9]{1,8})\.([0-9]{1,8})\.([0-9]{1,8})$",RegexOptions.CultureInvariant);
  static readonly Regex TagBase=new Regex(@"^v([0-9]{1,8}\.[0-9]{1,8}\.[0-9]{1,8})(?:[-+].*)?$",RegexOptions.CultureInvariant);
  static readonly Regex HashFormat=new Regex(@"^[0-9a-f]{64}$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
  internal static readonly IComparer<string> ReleaseOrder=Comparer<string>.Create((x,y)=>{
   Version a=Core(x),b=Core(y);if(a==null||b==null)return StringComparer.Ordinal.Compare(x,y);int v=a.CompareTo(b);if(v!=0)return v;
   int ax=x.IndexOf('-'),by=y.IndexOf('-');if(ax<0||by<0)return ax<0?(by<0?0:1):-1;
   var aa=Regex.Matches(x.Substring(ax+1).Split('+')[0],@"[0-9]+|[^0-9]+");var bb=Regex.Matches(y.Substring(by+1).Split('+')[0],@"[0-9]+|[^0-9]+");
   for(int i=0;i<Math.Min(aa.Count,bb.Count);i++){string s=aa[i].Value,t=bb[i].Value;bool na=Char.IsDigit(s[0]),nb=Char.IsDigit(t[0]);if(na&&nb){s=s.TrimStart('0');t=t.TrimStart('0');v=s.Length.CompareTo(t.Length);if(v!=0)return v;}else if(na!=nb)return na?-1:1;v=StringComparer.Ordinal.Compare(s,t);if(v!=0)return v;}return aa.Count.CompareTo(bb.Count);
  });
  internal static bool IsBaseTag(string tag){return tag!=null&&BaseTag.IsMatch(tag);}
  internal static Version Core(string tag){var m=TagBase.Match(tag??"");Version v;return m.Success&&Version.TryParse(m.Groups[1].Value,out v)?v:null;}
  internal static string Url(string kind,int page){if(kind!="latest"&&kind!="releases"&&kind!="tags")throw new IOException(UiText.T("目录类型无效。"));return Repo+(kind=="latest"?"releases/latest":kind+"?per_page="+PageSize+"&page="+page);}
  internal static bool SafeApi(Uri uri,string kind,int page) {
   if(uri==null||!uri.IsAbsoluteUri||uri.Scheme!="https"||uri.Host!="api.github.com"||!uri.IsDefaultPort||uri.UserInfo.Length!=0||uri.Fragment.Length!=0)return false;
   string which=kind=="latest"?"releases/latest":kind;
   if(uri.AbsolutePath!="/repos/larpcity/larp/"+which&&uri.AbsolutePath!="/repositories/1484590534/"+which)return false;
   if(kind=="latest")return uri.Query.Length==0;
   string[] parts=uri.Query.TrimStart('?').Split('&');return parts.Length==2&&parts.Contains("per_page="+PageSize)&&parts.Contains("page="+page);
  }
  static bool HasNext(string header,string kind,int page) {
   if(String.IsNullOrWhiteSpace(header))return false;bool found=false;
   foreach(var chunk in header.Split(',')){
    if(!Regex.IsMatch(chunk,@"(?:^|;)\s*rel\s*=\s*""?next""?\s*(?:;|$)",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant))continue;
    var m=Regex.Match(chunk,@"^\s*<([^>]+)>");Uri target;if(found||!m.Success||!Uri.TryCreate(m.Groups[1].Value,UriKind.Absolute,out target)||!SafeApi(target,kind,page+1))throw new IOException(UiText.T("官方分页地址异常，目录未更新。"));found=true;}
   return found;
  }
  static InventoryPage Network(string kind,int page,CancellationToken token){
    Uri u=new Uri(Url(kind,page));for(int i=0;i<3;i++){token.ThrowIfCancellationRequested();
     if(!SafeApi(u,kind,page))throw new IOException(UiText.T("未跟随非官方地址。"));ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;var req=(HttpWebRequest)WebRequest.Create(u);req.Method="GET";req.UserAgent="LarpLauncher/OfficialDirectory";req.Accept="application/vnd.github+json";req.AllowAutoRedirect=false;req.Timeout=12000;req.ReadWriteTimeout=12000;req.AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate;
     // HTTPS certificate validation remains the system default.
     using(token.Register(req.Abort)){try{using(var res=(HttpWebResponse)req.GetResponse()){
       int status=(int)res.StatusCode;if(status>=300&&status<400){Uri next;if(!Uri.TryCreate(u,res.Headers["Location"],out next)||!SafeApi(next,kind,page))throw new IOException(UiText.T("未跟随非官方重定向。"));u=next;continue;}
       if(status!=200)throw new IOException(UiText.T("官方服务未返回有效列表。"));
       using(var input=res.GetResponseStream())using(var ms=new MemoryStream()){byte[] buf=new byte[16384];int n;while((n=input.Read(buf,0,buf.Length))>0){token.ThrowIfCancellationRequested();if(ms.Length+n>Limit)throw new IOException(UiText.T("官方元数据过大，未使用不完整目录。"));ms.Write(buf,0,n);}return new InventoryPage(new UTF8Encoding(false,true).GetString(ms.ToArray()),res.Headers["Link"]);}
     }}catch(WebException e){token.ThrowIfCancellationRequested();using(var res=e.Response as HttpWebResponse){if(kind=="latest"&&res!=null&&(int)res.StatusCode==404)return new InventoryPage("null");if(res!=null&&((int)res.StatusCode==403||(int)res.StatusCode==429))throw new IOException(UiText.T("GitHub 暂时拒绝查询或已限流，请稍后重试。"));throw new IOException(UiText.T("无法读取 GitHub 官方")+(kind=="latest"?UiText.T("最新稳定版"):kind=="tags"?UiText.T("标签"):UiText.T("发布"))+"（"+(res==null?e.Status.ToString():"HTTP "+(int)res.StatusCode)+UiText.T("），请稍后重试。"));}}}
    }throw new IOException(UiText.T("重定向过多。"));
  }
  internal static InventorySnapshot Fetch(CancellationToken token){return Load(Network,token);}
  internal static InventorySnapshot Load(Func<string,int,CancellationToken,InventoryPage> get,CancellationToken token){
   var json=new JavaScriptSerializer{MaxJsonLength=Limit,RecursionLimit=40};var all=new Dictionary<string,OfficialRow>(StringComparer.Ordinal);long consumed=0;
   Func<string,int,InventoryPage> read=(k,p)=>{token.ThrowIfCancellationRequested();var part=get(k,p,token);token.ThrowIfCancellationRequested();if(part==null||part.Json==null||part.Json.Length>Limit||(consumed+=part.Json.Length)>48*1024*1024)throw new IOException(UiText.T("官方目录不完整或超出大小限制。"));return part;};
   foreach(string k in new[]{"releases","tags"}){var seenPages=new HashSet<string>(StringComparer.Ordinal);for(int p=1;;p++){if(p>300)throw new IOException(UiText.T("官方目录超过安全分页边界，不使用部分结果。"));var part=read(k,p);if(!part.Json.TrimStart().StartsWith("[",StringComparison.Ordinal))throw new IOException(UiText.T("官方目录响应格式无效。"));int n;string first,last;
     if(k=="releases"){var rows=json.Deserialize<ReleaseCatalog.ReleaseJson[]>(part.Json);n=rows.Length;first=n==0?"":Tag(rows[0].tag_name);last=n==0?"":Tag(rows[n-1].tag_name);foreach(var rel in rows){if(rel==null)throw new IOException(UiText.T("官方发布记录无效。"));if(rel.draft)continue;var t=Tag(rel.tag_name);if(!all.ContainsKey(t))all[t]=Release(rel);}}
     else{var rows=json.Deserialize<GitTag[]>(part.Json);n=rows.Length;first=n==0?"":Tag(rows[0].name);last=n==0?"":Tag(rows[n-1].name);foreach(var raw in rows){if(raw==null)throw new IOException(UiText.T("标签无效。"));string t=Tag(raw.name);if(!all.ContainsKey(t))all[t]=new OfficialRow{Tag=t,TagOnly=true,Published="",Platforms=UiText.T("源码标签 · 无 Release 附件"),Downloads=new[]{SourceDownload(t)}};}}
     if(n>PageSize||n>0&&!seenPages.Add(first+"\n"+last+"\n"+n))throw new IOException(UiText.T("官方分页重复或不一致。"));bool more=HasNext(part.Link,k,p);if(!more&&n<PageSize)break;if(n==0)throw new IOException(UiText.T("分页链不完整。"));
   }}
   var latestPart=read("latest",1);var latest=latestPart.Json.Trim()=="null"?null:json.Deserialize<ReleaseCatalog.ReleaseJson>(latestPart.Json);OfficialRow current=null;
   if(latest!=null){if(latest.draft||latest.prerelease||!all.TryGetValue(Tag(latest.tag_name),out current)||current.TagOnly||current.Preview)throw new IOException(UiText.T("官方最新发布和完整目录不同步，请稍后重试。"));}
   else if(all.Values.Any(x=>!x.TagOnly&&!x.Preview))throw new IOException(UiText.T("官方最新稳定版暂不可确认，请稍后重试。"));
   var sorted=all.Values.OrderBy(x=>x.TagOnly?1:0).ThenByDescending(x=>x.Published,StringComparer.Ordinal).ThenByDescending(x=>Core(x.Tag)).ThenBy(x=>x.Tag,StringComparer.Ordinal).ToArray();
   return new InventorySnapshot{Rows=sorted,Latest=current,CheckedAt=DateTimeOffset.Now};
  }
  static DirectoryDownloadItem SourceDownload(string tag){
    string escaped=String.Join("/",tag.Split('/').Select(Uri.EscapeDataString));
    Uri url=new Uri("https://github.com/larpcity/larp/archive/refs/tags/"+escaped+".zip");
    string saveName=LocalFiles.ExportName("larp-"+tag+"-source","larp-source",".zip");
    return new DirectoryDownloadItem(tag,saveName,saveName,"",url,0,true,false,10);
  }
  static string Tag(string t){if(String.IsNullOrWhiteSpace(t)||t.Length>200||t.Any(c=>Char.IsControl(c)||Char.GetUnicodeCategory(c)==UnicodeCategory.Format))throw new IOException(UiText.T("官方版本名格式异常。"));return t;}
  static OfficialRow Release(ReleaseCatalog.ReleaseJson r){
    var row=new OfficialRow{Tag=Tag(r.tag_name),Preview=r.prerelease,Published=""};DateTimeOffset stamp;if(DateTimeOffset.TryParse(r.published_at,CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out stamp))row.Published=stamp.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss",CultureInfo.InvariantCulture);
    bool amd=false,linux=false,zip=false,other=false;
    var downloads=new List<DirectoryDownloadItem>();
    string tagEsc=Regex.Escape(row.Tag.ToLowerInvariant());
    foreach(var a in r.assets??new ReleaseCatalog.AssetJson[0]){
     if(a==null)continue;Uri url;if(!Uri.TryCreate(a.browser_download_url,UriKind.Absolute,out url)||url.Scheme!="https"||url.Host!="github.com"||!url.IsDefaultPort||url.UserInfo.Length!=0||url.Query.Length!=0||url.Fragment.Length!=0)continue;
     string assetName=a.name??"";
     string expected="/larpcity/larp/releases/download/"+Uri.EscapeDataString(row.Tag)+"/"+Uri.EscapeDataString(assetName);if(!String.Equals(url.AbsolutePath,expected,StringComparison.Ordinal))continue;
     string n=assetName.ToLowerInvariant();if(n.Length==0||n.Length>255)continue;zip=true;
     bool isAmdPkg=Regex.IsMatch(n,"^larp-"+tagEsc+@"-(?:amd-)?windows-amd-(?:full|update)\.zip$")||(row.Tag.Contains("-amd")&&Regex.IsMatch(n,"^larp-"+tagEsc+@"-windows-(?:full|update)\.zip$"));
     bool isNvPkg=!isAmdPkg&&Regex.IsMatch(n,"^larp-"+tagEsc+@"-windows(?:-nvidia)?-(?:full|update)\.zip$");
     if(isAmdPkg)amd=true;else if(isNvPkg)row.Nvidia=true;else if(n.Contains("linux")&&n.EndsWith(".zip"))linux=true;else if(n.EndsWith(".zip")||n.EndsWith(".exe")||n.EndsWith(".7z"))other=true;
     if(a.size>=1&&a.size<=ReleaseCatalog.MaxPackageSize){
       string hash=a.digest!=null&&a.digest.StartsWith("sha256:",StringComparison.OrdinalIgnoreCase)?a.digest.Substring(7):"";
       if(!HashFormat.IsMatch(hash))hash=Regex.Match(r.body??"",Regex.Escape(assetName)+@"[^\r\n]{0,180}?\b([0-9a-f]{64})\b",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant).Groups[1].Value;
       if(!HashFormat.IsMatch(hash))hash="";
       bool isWinRuntime=(n.EndsWith(".zip")||n.EndsWith(".exe"))&&!n.Contains("linux")&&!n.Contains("macos")&&!n.Contains("darwin")&&(isNvPkg||isAmdPkg||n.Contains("windows")||n.Contains("win64")||n.EndsWith(".exe"));
       int prio=isNvPkg?(n.Contains("-update.zip")?1:0):isAmdPkg?(n.Contains("-update.zip")?3:2):isWinRuntime?4:(n.EndsWith(".zip")||n.EndsWith(".7z")||n.EndsWith(".tar.gz")?5:6);
       string ext=Path.GetExtension(assetName);
       string saveName=LocalFiles.ExportName(Path.GetFileNameWithoutExtension(assetName),"larp-asset",ext);
       ReleasePackage verifiedPackage=null;
       if(StableWindows.Eq(row.Tag,StableWindows.Tag130) || ReleaseCatalog.IsFutureRuntime(row.Tag)){
         // A full ZIP establishes its own executable and script pair. Partial future ZIPs stay download-only.
         if(isNvPkg && n.EndsWith("-full.zip"))verifiedPackage=ReleaseCatalog.FindPackage(r,"FULL",assetName);
         else if(StableWindows.Eq(row.Tag,StableWindows.Tag130) && isNvPkg && n.EndsWith("-update.zip"))
           verifiedPackage=ReleaseCatalog.FindPackage(r,"UPDATE",assetName);
         isWinRuntime=verifiedPackage!=null;
         if(verifiedPackage!=null)hash=verifiedPackage.Hash;
       }
       downloads.Add(new DirectoryDownloadItem(row.Tag,assetName,saveName,hash,url,a.size,false,isWinRuntime,prio,verifiedPackage));
     }
    }
    downloads.Add(SourceDownload(row.Tag));
    row.Downloads=downloads.OrderBy(d=>d.Priority).ThenBy(d=>d.Name,StringComparer.OrdinalIgnoreCase).ToArray();
    row.Amd=amd;
    var ps=new List<string>();if(row.Nvidia)ps.Add("Windows NVIDIA");if(amd)ps.Add("Windows AMD");if(linux)ps.Add("Linux");if(other)ps.Add(UiText.T("其他附件"));row.Platforms=ps.Count>0?String.Join(" / ",ps):zip?UiText.T("未识别平台的附件"):UiText.T("无发布附件");
    if(!r.prerelease&&IsBaseTag(row.Tag)){Version number=Core(row.Tag);var full=ReleaseCatalog.FindPackage(r,"FULL");var update=ReleaseCatalog.FindPackage(r,"UPDATE");if(full!=null)row.Install=new OfficialRelease(row.Tag,number,full,update);}
    return row;
  }
  public sealed class GitTag{public string name{get;set;}}
 }
}
