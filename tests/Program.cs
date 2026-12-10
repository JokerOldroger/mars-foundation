using DialConsole;
string root=Path.Combine(Path.GetTempPath(),"dial-console-tests-"+Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
async Task Git(string cwd,params string[] args){var r=await GitService.Run(cwd,args);if(r.Code!=0)throw new Exception(r.Output);}
void Check(bool ok,string name){if(!ok)throw new Exception(name);Console.WriteLine("PASS "+name);}
async Task Commit(string dir,string filename){
    File.WriteAllText(Path.Combine(dir,filename),Guid.NewGuid().ToString());await Git(dir,"add",filename);
    await Git(dir,"-c","user.name=Dial Test","-c","user.email=test@example.invalid","commit","-m","fixture");
}
try{
    await Git(root,"init","--bare","--initial-branch=main","origin.git");
    await Git(root,"clone","origin.git","first");
    var a=Path.Combine(root,"first");var b=Path.Combine(root,"second");
    await Commit(a,"base");await Git(a,"push","-u","origin","main");await Git(root,"clone","origin.git","second");
    var t=await GitService.Inspect(a);Check(t.Block==""&&t.Branch=="main","preview");
    await Commit(a,"next");Check(await GitService.Execute(a,"push",t.Token)=="Push complete","push");
    var head=(await GitService.Run(a,"rev-parse","HEAD")).Output;
    Check(head==(await GitService.Run(root,"--git-dir=origin.git","rev-parse","main")).Output,"remote SHA");
    Check(await GitService.Execute(a,"push",t.Token)=="Up to date","up to date");
    await Commit(b,"conflict");var u=await GitService.Inspect(b);
    Check(await GitService.Execute(b,"push",u.Token)=="Remote rejected push","reject divergence");
    Check(await GitService.Execute(b,"fetch",u.Token)=="Fetch complete","fetch");
    await SocketChecks.Run(root,a);
    await Git(a,"checkout","-b","another");Check(await GitService.Execute(a,"push",t.Token)=="Target changed; preview again","stale preview");
    Check(head==(await GitService.Run(root,"--git-dir=origin.git","rev-parse","main")).Output,"rejected pushes preserved remote");
    await Git(a,"checkout","--detach");Check((await GitService.Inspect(a)).Block=="Detached HEAD","detached");
}finally{foreach(var f in Directory.GetFiles(root,"*",SearchOption.AllDirectories))File.SetAttributes(f,FileAttributes.Normal);Directory.Delete(root,true);}


