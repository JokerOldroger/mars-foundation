using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

namespace DialConsole;

public record GitTarget(string Branch,string Remote,string Ref,string Url,string Block)
{
    public string Target => Remote+"/"+Ref.Replace("refs/heads/","");
    public string Token => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\n",Branch,Remote,Ref,Url,Block))));
}
public static class GitService
{
    public static async Task<(int Code,string Output)> Run(string dir,params string[] args)
    {
        var start=new ProcessStartInfo("git"){ WorkingDirectory=dir,UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true };
        start.Environment["GIT_TERMINAL_PROMPT"]="0";
        start.Environment["GCM_INTERACTIVE"]="Never";
        foreach(string arg in args) start.ArgumentList.Add(arg);
        using var proc=Process.Start(start) ?? throw new IOException("Git unavailable");
        var stdout=proc.StandardOutput.ReadToEndAsync();
        var stderr=proc.StandardError.ReadToEndAsync();
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(45));
        try { await proc.WaitForExitAsync(timeout.Token); }
        catch(OperationCanceledException){proc.Kill(true); throw new TimeoutException("Git timed out");}
        return (proc.ExitCode,((await stdout)+"\n"+(await stderr)).Trim());
    }
    public static async Task<GitTarget> Inspect(string dir)
    {
        string branch=(await Run(dir,"symbolic-ref","-q","--short","HEAD")).Output;
        if(string.IsNullOrEmpty(branch)) return new("","","","","Detached HEAD");
        var remote=await Run(dir,"config","--get","branch."+branch+".remote");
        var merge=await Run(dir,"config","--get-all","branch."+branch+".merge");
        string block="";
        if(remote.Code!=0 || !merge.Output.StartsWith("refs/heads/") || merge.Output.Contains('\n') || remote.Output==".") block="No single remote upstream";
        var url=block=="" ? await Run(dir,"remote","get-url","--push","--all",remote.Output) : (Code:1,Output:"");
        if(block=="" && (url.Code!=0 || url.Output.Contains('\n'))) block="Ambiguous push destination";
        if(block=="" && (await Run(dir,"config","--bool","--get","remote."+remote.Output+".mirror")).Output=="true") block="Mirror remote";
        foreach(var marker in new[]{"MERGE_HEAD","rebase-merge","rebase-apply"})
        {
            var file=(await Run(dir,"rev-parse","--git-path",marker)).Output;
            var path=Path.GetFullPath(file,dir);
            if(File.Exists(path)||Directory.Exists(path)) block="Merge or rebase in progress";
        }
        return new(branch,remote.Output,merge.Output,url.Output,block);
    }
    public static async Task<string> Execute(string dir,string action,string token)
    {
        var target=await Inspect(dir);
        if(token!=target.Token) return "Target changed; preview again";
        if(target.Block!="") return target.Block;
        var result=action switch {
            "fetch"=>await Run(dir,"fetch","--",target.Remote),
            "push"=>await Run(dir,"-c","push.followTags=false","-c","push.recurseSubmodules=no","push","--porcelain","--",target.Remote,"refs/heads/"+target.Branch+":"+target.Ref),
            _=>throw new ArgumentException("Unknown Git action")
        };
        if(result.Code==0) return action=="fetch"?"Fetch complete":result.Output.Contains("[up to date]")?"Up to date":"Push complete";
        if(result.Output.Contains("reject",StringComparison.OrdinalIgnoreCase)) return "Remote rejected push";
        if(new[]{"auth","credential","permission denied","error: 403","error: 401"}.Any(message=>result.Output.Contains(message,StringComparison.OrdinalIgnoreCase)))return "Authentication failed";
        return "Git failed (exit "+result.Code+")";
    }
}
