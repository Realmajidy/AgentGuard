using AgentGuard.Core.Tokens;
using System.Security.Cryptography;

namespace AgentGuard.Infrastructure.Filesystem;

public sealed record ContextFile(string Path,long Bytes,string Reason);
public sealed record ContextReport(string Root,int Files,long TextBytes,long Avoidable,string[] Languages,
    ContextFile[] Suggestions,ContextFile[] Large,bool Partial,int Sensitive,long HashedBytes,string[] RecommendedRules);

public static class ContextScan
{
    private static readonly Dictionary<string,string> Extensions = new(StringComparer.OrdinalIgnoreCase)
    {
        [".cs"]="C#",[".csproj"]="MSBuild",[".sln"]="Solution",[".cpp"]="C++",[".c"]="C",[".h"]="C/C++",
        [".py"]="Python",[".java"]="Java",[".kt"]="Kotlin",[".js"]="JavaScript",[".tsx"]="TypeScript",[".ts"]="TypeScript",
        [".jsx"]="JavaScript",[".go"]="Go",[".rs"]="Rust",[".swift"]="Swift",[".php"]="PHP",[".dart"]="Dart",
        [".css"]="CSS",[".html"]="HTML",[".md"]="Markdown",[".txt"]="Text",[".json"]="JSON",[".xml"]="XML",
        [".xaml"]="XAML",[".log"]="Log",[".yaml"]="YAML",[".yml"]="YAML",[".lock"]="Lockfile",[".sql"]="SQL",
        [".ps1"]="PowerShell",[".toml"]="TOML",[".map"]="Source map",[".vue"]="Vue",[".rb"]="Ruby",[".sh"]="Shell"
    };

    private static bool Sensitive(string name, string fullPath)
    {
        if (name.StartsWith(".env", StringComparison.Ordinal) ||
            name is ".npmrc" or ".netrc" or "id_rsa" or "id_ed25519" or "auth.json" or "credentials.json" or "secrets.json")
            return true;
        if (name.EndsWith(".pem", StringComparison.Ordinal) || name.EndsWith(".key", StringComparison.Ordinal) ||
            name.EndsWith(".pfx", StringComparison.Ordinal) || name.EndsWith(".p12", StringComparison.Ordinal))
            return true;
        if (name.Contains("secret", StringComparison.Ordinal) || name.Contains("credential", StringComparison.Ordinal) ||
            name.Contains("password", StringComparison.Ordinal))
            return true;
        // Agent profile configuration can hold provider settings; source files named config.json stay reviewable.
        return name is "config.json" && (fullPath.Contains(@"\.gemini\", StringComparison.OrdinalIgnoreCase) ||
            fullPath.Contains(@"\.codex\", StringComparison.OrdinalIgnoreCase) ||
            fullPath.Contains(@"\.aws\", StringComparison.OrdinalIgnoreCase));
    }

    public static ContextReport Analyze(string root, bool verifyDuplicates, CancellationToken token)
    {
        MaintenanceScope.CheckPath(root);
        if (!Directory.Exists(root)) throw new DirectoryNotFoundException(root);
        var policy = ProjectPolicy.Load(root);
        var languages = new Dictionary<string,int>();
        var candidates = new List<ContextFile>();
        var suggestions = new List<ContextFile>();
        var large = new List<ContextFile>();
        var rules = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var queue = new Queue<(string Path,int Depth)>();
        queue.Enqueue((root,0));
        long bytes=0, hashed=0;
        int files=0, sensitive=0, budget=15000;
        bool partial=false;
        while (budget>0 && queue.TryDequeue(out var dir))
        {
            token.ThrowIfCancellationRequested();
            try
            {
                MaintenanceScope.CheckPath(dir.Path);
                foreach (var item in new DirectoryInfo(dir.Path).EnumerateFileSystemInfos())
                {
                    if (--budget<0) { partial=true; break; }
                    token.ThrowIfCancellationRequested();
                    if ((item.Attributes & FileAttributes.ReparsePoint)!=0) { partial=true; continue; }
                    var name=item.Name.ToLowerInvariant();
                    if (item is DirectoryInfo)
                    {
                        if (name is ".git" or ".ssh" or ".agentguard" or ".aws" or ".gnupg")
                        { if (name==".git") rules.Add(".git/"); continue; }
                        if (dir.Depth>=10 || item.FullName.Length>480) { partial=true; continue; }
                        if (policy.SkipDirectories.Contains(name, StringComparer.OrdinalIgnoreCase)) rules.Add(name+"/");
                        queue.Enqueue((item.FullName,dir.Depth+1));
                        continue;
                    }
                    files++;
                    if (Sensitive(name, item.FullName))
                    { sensitive++; continue; }
                    if (!Extensions.TryGetValue(item.Extension,out var language)) continue;
                    long size=((FileInfo)item).Length;
                    bytes=checked(bytes+size);
                    string path=Path.GetRelativePath(root,item.FullName);
                    string reason=policy.Recommend(path,size);
                    if (size>=256*1024) large.Add(new(path,size,"Large text file"));
                    if (name.EndsWith(".log")) { reason="Log output"; rules.Add("*.log"); }
                    else if (name.EndsWith(".g.cs") || name.EndsWith(".generated.cs")) reason="Generated source";
                    if (reason != "Review if relevant")
                    {
                        suggestions.Add(new(path,size,reason));
                        if (!path.Split('\\').SkipLast(1).Any(p=>policy.SkipDirectories.Contains(p,StringComparer.OrdinalIgnoreCase)))
                            rules.Add(path.Replace('\\','/'));
                        continue;
                    }
                    languages[language]=languages.GetValueOrDefault(language)+1;
                    if (size>0 && size<=1048576 && verifyDuplicates) candidates.Add(new(path,size,"Identical contents"));
                }
            }
            catch(Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                if (dir.Depth==0) throw;
                partial=true;
            }
        }
        foreach(var group in candidates.GroupBy(f=>f.Bytes).Where(g=>g.Count()>1))
        {
            var seen = new Dictionary<string,string>();
            foreach(var file in group)
            {
                token.ThrowIfCancellationRequested();
                if (hashed+file.Bytes>8*1024*1024) { partial=true; break; }
                try
                {
                    using var stream=File.Open(MaintenanceScope.CheckPath(Path.Combine(root,file.Path)),FileMode.Open,FileAccess.Read,FileShare.Read);
                    if (stream.Length!=file.Bytes) { partial=true; continue; }
                    hashed+=file.Bytes;
                    string hash=Convert.ToHexString(SHA256.HashData(stream));
                    if (!seen.TryAdd(hash,file.Path)) suggestions.Add(file with { Reason="Duplicate of "+seen[hash] });
                }
                catch(Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException) { partial=true; }
            }
        }
        return new(root,files,bytes,suggestions.Sum(f=>f.Bytes),
            languages.OrderByDescending(x=>x.Value).Select(x=>$"{x.Key} · {x.Value}").ToArray(),
            suggestions.OrderByDescending(f=>f.Bytes).ToArray(),large.OrderByDescending(f=>f.Bytes).ToArray(),
            partial,sensitive,hashed,rules.Order().ToArray());
    }
}
