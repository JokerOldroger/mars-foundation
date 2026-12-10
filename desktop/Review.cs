using System.Runtime.InteropServices;
using System.Text.Json;

namespace DialConsole;

public sealed record Mark(string Id,string Type,string Section,string Quote,string Before,string After,string Match,string Source,string Hint);
public sealed record Report(int Version,string ManuscriptId,string ReportId,Mark[] Marks);
public sealed class Review(Settings cfg,Func<object>? wordFactory=null,bool showWord=true)
{
    private Report? report;
    private dynamic? word,doc;
    private int index;
    private bool located;
    [DllImport("oleaut32.dll",PreserveSig=true)]
    private static extern int GetActiveObject(ref Guid clsid,IntPtr reserved,
        [MarshalAs(UnmanagedType.IUnknown)] out object? instance);
    private static object OpenWord(){
        Type type=Type.GetTypeFromProgID("Word.Application") ?? throw new InvalidOperationException("Desktop Word required");
        Guid clsid=type.GUID;
        if(GetActiveObject(ref clsid,IntPtr.Zero,out var running)>=0 && running!=null)return running;
        return Activator.CreateInstance(type) ?? throw new InvalidOperationException("Word could not start");
    }
    private dynamic OpenManuscript(){
        foreach(dynamic open in word!.Documents)
            if(string.Equals(open.FullName,cfg.Manuscript,StringComparison.OrdinalIgnoreCase))return open;
        return word.Documents.Open(cfg.Manuscript);
    }
    private Form? detail;
    private string Key=>report!.ManuscriptId+"/"+report.ReportId;
    public string Status=>report==null?"Import a report":$"{index+1}/{report.Marks.Length} · {report.Marks[index].Type} · {report.Marks[index].Section}";
    public void Import(string path,string manuscript){
        var r=JsonSerializer.Deserialize<Report>(File.ReadAllText(path),new JsonSerializerOptions{PropertyNameCaseInsensitive=true});
        if(r==null||r.Version!=1||string.IsNullOrWhiteSpace(r.ReportId)||string.IsNullOrWhiteSpace(r.ManuscriptId)||r.Marks is not {Length:>0}||r.Marks.Any(m=>string.IsNullOrEmpty(m.Id)||string.IsNullOrEmpty(m.Quote))||r.Marks.Select(m=>m.Id).Distinct().Count()!=r.Marks.Length) throw new InvalidDataException("Invalid v1 report");
        if(!File.Exists(manuscript)) throw new FileNotFoundException("Choose a Word manuscript");
        report=r;doc=null;located=false;cfg.Manuscript=manuscript;cfg.Report=path;
        cfg.Reviewed.TryAdd(Key,[]);index=Math.Max(0,Array.FindIndex(r.Marks,m=>m.Id==cfg.Bookmark.GetValueOrDefault(Key)));cfg.Save();
    }
    private static bool InContext(ReadOnlySpan<char> before,ReadOnlySpan<char> after,Mark mark) =>
        before.EndsWith(mark.Before??"",StringComparison.Ordinal) && after.StartsWith(mark.After??"",StringComparison.Ordinal);
    public static List<int> Matches(string text,Mark m){
        var all=new List<int>();var contextual=new List<int>();
        for(int pos=0;pos<text.Length;){
            int hit=text.IndexOf(m.Quote,pos,StringComparison.Ordinal);if(hit<0) break;
            all.Add(hit);pos=hit+1;
            if(InContext(text.AsSpan(0,hit),text.AsSpan(hit+m.Quote.Length),m))contextual.Add(hit);
        }
        return contextual.Count>0?contextual:all;
    }
    public string Navigate(int direction,bool mark=false){
        if(report==null)return Status;
        if(mark && !located)return "Locate passage first";
        located=false;
        if(mark)cfg.Reviewed[Key].Add(report.Marks[index].Id);
        if(direction!=0)for(int i=0;i<report.Marks.Length;i++){
            index=(index+report.Marks.Length+Math.Sign(direction))%report.Marks.Length;
            if(!cfg.Reviewed[Key].Contains(report.Marks[index].Id))break;
        }
        cfg.Bookmark[Key]=report.Marks[index].Id;cfg.Save();
        if(cfg.Reviewed[Key].Count==report.Marks.Length)return "All reviewed";
        var m=report.Marks[index];detail?.Close();
        word??=(wordFactory??OpenWord)();
        doc??=OpenManuscript();if(showWord)word!.Visible=true;
        // Word Find returns actual ranges even when tables or fields change character offsets.
        dynamic range=doc!.Content; int end=range.End;
        var candidates=new List<(int Start,int End,string Label,bool Context)>();
        while((int)range.Start<end){
            dynamic find=range.Find;find.ClearFormatting();find.Text=m.Quote.Length>220?m.Quote[..220]:m.Quote;
            find.Forward=true;find.Wrap=0;find.MatchCase=true;find.MatchWildcards=false;
            if(!(bool)find.Execute())break;
            int start=range.Start;int stop=Math.Min(end,start+m.Quote.Length);
            string actual=doc.Range(start,stop).Text??"";
            if(actual==m.Quote){
                string before=doc.Range(Math.Max(0,start-Math.Max(35,m.Before?.Length??0)),start).Text??"";
                string after=doc.Range(stop,Math.Min(end,stop+Math.Max(35,m.After?.Length??0))).Text??"";
                candidates.Add((start,stop,before+"〔"+actual+"〕"+after,InContext(before,after,m)));
            }
            range=doc.Range(start+1,end);
        }
        if(candidates.Any(c=>c.Context))candidates.RemoveAll(c=>!c.Context);
        if(candidates.Count==0)return "Text not found";
        int n=candidates.Count==1?0:Dialogs.Pick("Choose matching passage",candidates.Select(c=>c.Label).ToArray());
        if(n<0)return "Selection cancelled";
        doc.Range(candidates[n].Start,candidates[n].End).Select();if(showWord)word.Activate();located=true;return Status;
    }
    public string Toggle(){
        if(report==null)return Status;
        if(detail is {IsDisposed:false}){detail.Close();return Navigate(0);}
        var m=report.Marks[index];
        detail=new Form{Text="Report detail",Width=620,Height=360};
        detail.Controls.Add(new TextBox{Multiline=true,ReadOnly=true,Dock=DockStyle.Fill,ScrollBars=ScrollBars.Vertical,Text=string.Join(Environment.NewLine+Environment.NewLine,new[]{m.Quote,m.Match,m.Source,m.Hint}.Where(v=>!string.IsNullOrEmpty(v)))});
        detail.Show();return Status;
    }
}
