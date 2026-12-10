using System.Text.Json;
using System.Text.Json.Nodes;
using DialConsole;
internal static class Program
{
    static void Check(bool condition,string test){if(!condition)throw new Exception(test);Console.WriteLine("PASS "+test);}
    [STAThread] static void Main(string[] args){
        if(args.Length==2 && args[0]=="--inputs"){
            ApplicationConfiguration.Initialize();
            var repeated=new Mark("test","Similarity","Methods","same","two "," end","","","");
            Check(Review.Matches("one same. two same end",repeated).SequenceEqual(new[]{14}),"text context disambiguation");
            Check(Review.Matches("same / same",repeated with{Before="",After=""}).Count==2,"text ambiguity preserved");
            Check(Review.Matches("absent",repeated).Count==0,"unmatched text");
            var cfg=new Settings();var output=new FakeInput();var engine=new Engine(cfg,new Review(cfg),output);
            JsonObject Frame(string op,int value=0)=>new(){["op"]=op,["v"]=value};
            engine.Process(Frame("volume",42));Check(output.Level==42,"volume dispatch");
            engine.Process(Frame("down"));engine.Release();Check(output.Flags.SequenceEqual(new uint[]{2,4}),"link loss releases drag");
            engine.Process(Frame("down"));engine.Process(Frame("release"));Check(output.Flags.SequenceEqual(new uint[]{2,4,2,4}),"radio loss or mode exit releases drag");
            int count=output.Flags.Count;engine.SetTest(true);engine.Process(Frame("right"));engine.Process(Frame("volume",80));
            Check(output.Flags.Count==count && output.Level==42,"test inputs suppresses desktop effects");
            using var window=new ConsoleWindow(cfg,false){ShowInTaskbar=false,StartPosition=FormStartPosition.Manual,Location=new Point(-3000,-3000)};
            window.Show();Application.DoEvents();window.PerformLayout();window.Refresh();
            using var preview=new Bitmap(window.Width,window.Height);
            window.DrawToBitmap(preview,new Rectangle(0,0,preview.Width,preview.Height));
            int ink=0;
            for(int y=70;y<450;y+=3)for(int x=215;x<730;x+=3)
                if(preview.GetPixel(x,y).GetBrightness()<0.6)ink++;
            Check(ink>100,"device card and rows rendered");
            preview.Save(args[1],System.Drawing.Imaging.ImageFormat.Png);
            return;
        }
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
                }finally{
            if(word!=null){word.Documents.Close(0);word.Quit(0);System.Runtime.InteropServices.Marshal.FinalReleaseComObject(word);}
            for(int attempt=0;;attempt++){
                try{root.Delete(true);break;}catch(IOException) when(attempt<30){Thread.Sleep(200);}
            }
        }
    }
}


internal sealed class FakeInput:IWindowsInput
{
    public int Level=50;
    public List<uint> Flags=[];
    public int Volume(int? set=null,bool mute=false){if(set.HasValue)Level=set.Value;return Level;}
    public void Mouse(uint flags,int x=0,int y=0,int data=0)=>Flags.Add(flags);
}
