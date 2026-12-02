using System.Collections.Concurrent;
using System.IO;
using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;

// Bounded queue with periodic SQLite checkpoints in GuardianState.
internal sealed class GuardianEvents
{
    private const int Capacity=2048;
    private readonly ConcurrentDictionary<string,DateTimeOffset> events=new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string,AuditItem> previous=new(StringComparer.OrdinalIgnoreCase);
    private int overflow;
    internal int Count=>events.Count;
    internal KeyValuePair<string,DateTimeOffset>[] Snapshot()=>events.ToArray().OrderByDescending(x=>x.Value).Take(Capacity).ToArray();
    internal void Restore(IEnumerable<KeyValuePair<string,DateTimeOffset>>? snapshot,DateTimeOffset now)
    {
        Clear();
        foreach(var entry in (snapshot??[]).Where(x=>!string.IsNullOrWhiteSpace(x.Key)&&x.Key.Length<=32767&&x.Value<=now&&now-x.Value<TimeSpan.FromHours(24)).Take(Capacity))
            events[entry.Key]=entry.Value;
    }
    internal void MarkOverflow()=>Interlocked.Exchange(ref overflow,1);
    internal bool TakeOverflow()=>Interlocked.Exchange(ref overflow,0)!=0;
    internal void Signal(string path)
    {
        if(string.IsNullOrWhiteSpace(path)||path.Length>32767)return;
        if(events.Count>=Capacity&&!events.ContainsKey(path)){Interlocked.Exchange(ref overflow,1);return;}
        events[path]=DateTimeOffset.UtcNow;
    }
    internal void Clear(){events.Clear();previous.Clear();Interlocked.Exchange(ref overflow,0);}
    internal static string? ProposedFolder(TargetPreference? preference)
    {
        if(preference?.VolumeGuid is null)return null;
        try
        {
            var target=PreferredPaths.Target();
            return Path.Combine(target.Root,"ConfigMiPC-Traslados");
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception){return null;}
    }
    internal AuditItem[] Review(string[] roots,RuleSettings policy,int minimumMB,DateTimeOffset now,CancellationToken token)
    {
        var ready=new List<AuditItem>();
        if(policy.Level==1){Clear();return [];}
        var profile=Path.GetFullPath(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        foreach(var (path,time) in events.Where(x=>now-x.Value>=TimeSpan.FromMinutes(2)).OrderBy(x=>x.Value).Take(128).ToArray())
        {
            token.ThrowIfCancellationRequested();
            if(now-time<TimeSpan.FromMinutes(2))continue;
            if(now-time>TimeSpan.FromHours(24)){Forget(path,time);continue;}
            try
            {
                if(!roots.Any(root=>RuleStore.Under(path,root))||RuleStore.Excluded(path,policy)||!AuditService.AllowedPath(path,profile))
                {Forget(path,time);continue;}
                var info=new FileInfo(path);
                if(!info.Exists){Forget(path,time);continue;}
                var (category,assessment)=AuditService.Classify(info.Extension);
                if(!assessment.StartsWith("Revisar posible traslado",StringComparison.Ordinal)){Forget(path,time);continue;}
                var item=new AuditItem(path,info.Length,category,assessment,info.LastWriteTime);
                if(item.Bytes<Math.Clamp(minimumMB,10,10000)*1048576L&&RuleStore.Match(item,policy) is null){Forget(path,time);continue;}
                if(item.Modified.ToUniversalTime()>now.UtcDateTime.AddMinutes(-2)){previous[path]=item;continue;}
                if(previous.TryGetValue(path,out var old)&&old.Bytes==item.Bytes&&old.Modified==item.Modified)
                {
                    // Read-only metadata probe under a handle that refuses writers; no file content read.
                    using var locked=MigrationNative.OpenReadLocked(path);
                    if(locked.Length!=item.Bytes||File.GetLastWriteTime(path)!=item.Modified){previous[path]=item;continue;}
                    if(Forget(path,time))ready.Add(item);
                }
                else previous[path]=item;
            }
            catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
            {previous.Remove(path); /* retry when the file is stable; expires after 24h */ }
        }
        return ready.ToArray();
    }
    private bool Forget(string path,DateTimeOffset timestamp)
    {
        previous.Remove(path);
        return ((ICollection<KeyValuePair<string,DateTimeOffset>>)events).Remove(new(path,timestamp));
    }
}
