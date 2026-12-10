using System.Text.Json;
using System.Text.Json.Nodes;
using DialConsole;
internal static class Program
{
    static void Check(bool condition,string test){if(!condition)throw new Exception(test);Console.WriteLine("PASS "+test);}
    [STAThread] static void Main(string[] args){
        if(args.Length!=1)throw new ArgumentException("Provide sample directory");
        string sample=Path.GetFullPath(args[0]);
        var root=Directory.CreateTempSubdirectory("dial-word-");
        dynamic? word=null;
        try{
            string manuscript=Path.Combine(root.FullName,"sample.docx");
            File.Copy(Path.Combine(sample,"bench-notes.docx"),manuscript);
            string report=Path.Combine(sample,"review.json");
            var cfg=new Settings{StorageFolder=root.FullName};
            word=Activator.CreateInstance(Type.GetTypeFromProgID("Word.Application")!)!;
            word.DisplayAlerts=0;
            object instance=word;
            var review=new Review(cfg,()=>instance,false);
            review.Import(report,manuscript);
            Check(review.Navigate(0).Contains("Methods"),"first context");
            int first=word.Selection.Start;
            Check(word.Selection.Text=="The signal stabilized.","Word selected expected text");
            Check(review.Navigate(1).Contains("Results") && (int)word.Selection.Start>first,"second occurrence via context");
            Check(cfg.Reviewed.Values.Single().Count==0,"skip leaves item open");
            Check(review.Navigate(1,true).Contains("Methods"),"mark and advance");
            var saved=JsonSerializer.Deserialize<Settings>(File.ReadAllText(Path.Combine(root.FullName,"settings.json")))!;
            saved.StorageFolder=root.FullName;
            var reopened=new Review(saved,()=>instance,false);reopened.Import(report,manuscript);
            Check(reopened.Navigate(0).Contains("Methods") && saved.Reviewed.Values.Single().Contains("A2"),"resume progress");
            var absent=JsonNode.Parse(File.ReadAllText(report))!;absent["reportId"]="missing";absent["marks"]![0]!["quote"]="Missing text";
            var missing=Path.Combine(root.FullName,"missing.json");File.WriteAllText(missing,absent.ToJsonString());reopened.Import(missing,manuscript);
            Check(reopened.Navigate(0)=="Text not found","missing passage");
        }finally{if(word!=null)word.Quit(0);root.Delete(true);}
    }
}

