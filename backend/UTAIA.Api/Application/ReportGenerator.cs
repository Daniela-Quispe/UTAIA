using Microsoft.EntityFrameworkCore;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;
using System.Text.Json;
using Utaia.Domain;
using Utaia.Infrastructure;

namespace Utaia.Application;

public sealed record ReportPayload(string Course,string Period,string? Student,DateTime Generated,AcademicNotice Data,MetricSet? Metrics,
    string[] Findings,string[] Alerts,string[] Recommendations,TrendPoint[] Trend,string? Teacher=null,ReportGrades? Grades=null,
    ReportEdition? Edition=null,byte[]? Photo=null);
public sealed record ReportGrades(string[] Headers,string[][] Rows,string[] Notes);
public sealed class ReportGenerator(Analytics analytics,AlertsDb alerts,AcademicDb academic,ReportsDb db)
{
    public async Task<Report> Generate(Course c,ReportOptions options,CancellationToken ct,string? teacher=null,
        JsonElement ai=default,JsonElement analysis=default,byte[]? photo=null)
    {
        var student=options.StudentId;
        var data=await analytics.Load(c,ct,student);
        var ids=data.Students.Select(s=>s.Id).ToArray();
        var notices=await alerts.Alerts.AsNoTracking().Where(x=>x.CourseId==c.Id&&ids.Contains(x.StudentId))
            .OrderByDescending(x=>x.Date).ToArrayAsync(ct);
        var rec=await academic.Recommendations.AsNoTracking().Where(x=>x.CourseId==c.Id&&
            (x.StudentId==null&&student==null||x.StudentId!=null&&ids.Contains(x.StudentId.Value))&&x.State!="Descartada")
            .OrderByDescending(x=>x.Date).ToArrayAsync(ct);
        var metrics=Analytics.Metrics(data,notices.Count(x=>x.State=="Vigente"));
        var group=Analytics.Group(data,7,1);
        if(options.Part is int part)
        {
            var keys=data.Evaluation.FirstOrDefault(p=>p.Number==part)?.Components.SelectMany(x=>x.Items)
                .Select(x=>x.Key).ToHashSet()??[];
            var itemIds=data.Activities.Where(a=>keys.Contains(a.RemoteKey)).Select(a=>a.Id).ToHashSet();
            group=group.Where(a=>itemIds.Contains(a.Id)).ToArray();
            notices=notices.Where(a=>a.ActivityId is int id&&itemIds.Contains(id)).ToArray();
        }
        var findings=group.Where(x=>x.Average.HasValue).Take(5).Select(a=>$"{a.Name}: {a.Average:0.00} / 10 ({a.GradeCount} notas).").ToArray();
        var subject=student.HasValue?data.Students.Single().Name:null;
        ReportGrades? grades=null;
        if (data.Evaluation.Length>0)
        {
            string Grade(decimal? value) => value.HasValue ? value.Value.ToString("0.00") : "Pendiente";
            if (student.HasValue && Evaluation.Individual(data,data.Students.Single()) is { } score)
                grades=new(["Actividad","Nota / Escala","Aporte","Estado"],score.Parts.SelectMany(p=>p.Components.SelectMany(cc=>
                    cc.Items.Select(a=>new [] {$"{p.Number}P {cc.Code} · {a.Name}", $"{Grade(a.Grade)} / {a.Max:0.##}",
                        $"{Grade(a.Points)} / {a.Contribution:0.##}",a.State}))).ToArray(),
                    score.Parts.Select(p=>$"{p.Name} · {Grade(p.Score)} / {p.Max:0.##}").Append($"Nota final · {Grade(score.Final)} / 10").ToArray());
            else
            {
                var groupRows=Evaluation.Group(data);
                grades=new(["Estudiante","Primer parcial","Segundo parcial","Nota final"],
                    groupRows.Select(s=>new[] {s.Name,Grade(s.First),Grade(s.Second),Grade(s.Final)}).ToArray(),
                    ["ACD · 4 puntos por parcial. APE y aprendizaje autónomo · 3 puntos cada uno.",
                    "La nota final es el promedio de los dos parciales completos."]);
            }
        }
        var edition=ReportContent.Build(options,data,metrics,notices,rec,group,ai,analysis);
        var snapshot=new ReportPayload(c.Name,c.Period.Length>0?c.Period:"Sin período informado",subject,DateTime.UtcNow,data.Notice,metrics,
            findings,notices.Select(a=>
            {
                var unit=AlertEngine.RuleKinds.First(x=>x.Kind==a.Kind).Unit;
                var evidence=Json.Read<EvidenceValue[]>(a.Evidence)??[];
                return $"{AlertEngine.RuleName(a.Kind)} · {a.Activity} · {a.Observed:0.##} {unit} (umbral {a.Threshold:0.##} {unit}) · {a.State}. "
                    +string.Join(" · ",evidence.Take(3).Select(x=>$"{x.Indicator} · {x.Activity} ({x.Date:dd/MM/yyyy})"));
            }).ToArray(), rec.Select(r=>$"{r.Action} [{r.State}]").ToArray(),metrics.Trend,teacher,grades,edition,photo);
        var item=new Report { CourseId=c.Id, StudentId=student, Title=$"{ReportContent.Types[edition.Type]} · {subject??c.Name}",Payload=Json.Write(snapshot) };
        db.Reports.Add(item);
        await db.SaveChangesAsync(ct);
        return item;
    }

    private static readonly object Fonts=new();
    public byte[] Pdf(Report report)
    {
        lock(Fonts)
        {
            if(GlobalFontSettings.FontResolver==null) GlobalFontSettings.FontResolver=new ReportFonts();
        }
        var r=Json.Read<ReportPayload>(report.Payload)!;
        var studyReport=r.Edition?.Type is "plan-estudio" or "refuerzo";
        var rowSpacing=studyReport?11:12;
        var rowPadding=studyReport?5:6;
        using var doc=new PdfDocument();
        doc.Info.Title=report.Title;
        doc.Info.Author="UTAIA · Proyecto académico";
        var ink=new XSolidBrush(XColor.FromArgb(31,41,55));
        var gray=new XSolidBrush(XColor.FromArgb(90,97,110));
        var red=new XSolidBrush(XColor.FromArgb(153,27,27));
        var gold=new XSolidBrush(XColor.FromArgb(234,179,8));
        var bg=new XSolidBrush(XColor.FromArgb(250,246,244));
        var small=new XFont("UTAIA",9);
        var body=new XFont("UTAIA",11);
        var section=new XFont("UTAIA",14,XFontStyleEx.Bold);
        var title=new XFont("UTAIA",25,XFontStyleEx.Bold);
        XGraphics g=null!;
        double y=0,w=0;
        int pageNumber=0;
        Page();
        Line(r.Edition==null?"INFORME ACADÉMICO":ReportContent.Types[r.Edition.Type].ToUpperInvariant(),small,red,20);
        Line(r.Course,title,ink,33);
        if(r.Student!=null) Line(r.Student,section,ink,22);
        Line(r.Period,body,gray,20);
        if(r.Teacher is { Length:>0 }) Line($"Docente o responsable: {r.Teacher}",body,gray,18);
        Line($"Generado {Local(r.Generated)}  |  Datos {Local(r.Data.Synced)}",small,gray,17);
        Line($"Fuente: {r.Data.Source}  |  Referencia: {report.Id.ToString()[..8].ToUpperInvariant()}",small,gray,18);
        if(r.Edition?.Part is int p) Line($"Alcance: parcial {p}",small,gray,18);
        if(r.Data.Partial||r.Data.Synced==null)
            Block("Datos incompletos",r.Data.Warnings.Length>0?r.Data.Warnings:["La información del curso aún no está disponible."]);
        if(r.Data.Stale) Line("Última sincronización hace más de dos días.",small,red,20);
        if(r.Photo is {Length:>0})
        {
            using var photoStream=new MemoryStream(r.Photo);
            try
            {
                using var picture=XImage.FromStream(photoStream);
                var scale=67d/Math.Max(picture.PixelWidth,picture.PixelHeight);
                g.DrawImage(picture,44,y,picture.PixelWidth*scale,picture.PixelHeight*scale);
                y+=75;
            }
            catch(Exception ex) when(ex is ArgumentException or InvalidOperationException or NotSupportedException) { }
        }
        if(r.Edition is { } edition)
        {
            foreach(var item in edition.Sections.Where(s=>s.Code=="resumen")) DrawSection(item,edition.Charts);
            Block("Indicadores y cobertura",[]);
            GradeTable(new(["Indicador","Resultado","Cobertura"],edition.Indicators.Select(i=>new[]{i.Label,i.Value,i.Coverage}).ToArray(),[]));
            foreach(var item in edition.Sections.Where(s=>s.Code!="resumen")) DrawSection(item,edition.Charts);
        }
        else
        {
        y+=8;
        g.DrawRoundedRectangle(bg,new XRect(44,y,w-88,67),new XSize(10,10));
        var legacy=r.Metrics??throw new InvalidOperationException("El informe no contiene sus indicadores.");
        var metrics=new[] {("Promedio UTAIA",legacy.Average.HasValue?$"{legacy.Average:0.00} / 10":"Sin datos"),
            ("Estudiantes",legacy.Students.ToString()),("Progreso",legacy.Progress.HasValue?$"{legacy.Progress:0.#} %":"Sin datos"),
            ("Alertas vigentes",legacy.ActiveAlerts.ToString())};
        for(int i=0;i<metrics.Length;i++)
        {
            var x=56+(w-88)/4*i;
            g.DrawString(metrics[i].Item1,small,gray,new XPoint(x,y+21));
            g.DrawString(metrics[i].Item2,section,red,new XPoint(x,y+46));
        }
        y+=91;
        if(r.Grades!=null)
        {
            Block("Evaluación por parciales",r.Grades.Notes);
            GradeTable(r.Grades);
        }
        if(r.Trend.Length>0)
        {
            if(y+178>781) Page();
            Line("Evolución del rendimiento",section,ink,25);
            var sample=r.Trend.TakeLast(12).ToArray();
            var axisY=y+104;
            for(int tick=0;tick<=10;tick+=2)
            {
                var gy=axisY-tick*9;
                g.DrawLine(new XPen(XColor.FromArgb(229,231,235)),62,gy,w-44,gy);
                g.DrawString(tick.ToString(),small,gray,new XPoint(44,gy+3));
            }
            var bw=(w-115)/sample.Length;
            for(int i=0;i<sample.Length;i++)
            {
                var bar=Math.Max(1,(double)sample[i].Value*9);
                var x=74+i*bw;
                g.DrawRectangle(i==sample.Length-1?gold:red,x,axisY-bar,Math.Min(30,bw-5),bar);
                g.DrawString(sample[i].Date.ToString("dd/MM"),small,gray,new XPoint(x,axisY+15));
            }
            y=axisY+34;
        }
        Block("Hallazgos",r.Findings.Length==0?["Calificaciones insuficientes para destacar resultados."]:r.Findings);
        Block("Alertas",r.Alerts.Length==0?["Sin alertas registradas para esta selección."]:r.Alerts);
        Block("Recomendaciones",r.Recommendations.Length==0?["Sin propuestas registradas para esta selección."]:r.Recommendations);
        Block("Método y cobertura",[
            $"{legacy.Method}. Calificaciones disponibles para {legacy.Graded} de {legacy.Students} estudiantes.",
            $"Finalización disponible para {legacy.CompletionCoverage} de {legacy.CompletionExpected} registros esperados.",
            "Los indicadores dependen de los permisos, la cobertura y la fecha de sincronización. Las propuestas requieren revisión docente."
        ]);
        }
        g.Dispose();
        using var stream=new MemoryStream();
        doc.Save(stream,false);
        return stream.ToArray();

        static string Local(DateTime? utc) => utc.HasValue ? $"{utc.Value.AddHours(-5):dd/MM/yyyy HH:mm} (UTC-5)" : "Sin fecha";
        void Page()
        {
            if(pageNumber>0) g.Dispose();
            pageNumber++;
            var page=doc.AddPage(); page.Size=PdfSharp.PageSize.A4;
            g=XGraphics.FromPdfPage(page);
            w=page.Width.Point;
            g.DrawRectangle(red,0,0,w,8); g.DrawRectangle(gold,w-89,0,89,8);
            g.DrawString("UTAIA",section,red,new XPoint(44,41));
            g.DrawString("UNIVERSIDAD TÉCNICA DE AMBATO",small,gray,new XPoint(116,40));
            g.DrawLine(new XPen(XColor.FromArgb(229,231,235)),44,54,w-44,54);
            g.DrawLine(new XPen(XColor.FromArgb(229,231,235)),44,789,w-44,789);
            g.DrawString($"UTAIA · Proyecto académico · {report.Id.ToString()[..8].ToUpperInvariant()}",small,gray,new XPoint(44,806));
            g.DrawString($"Página {pageNumber}",small,gray,new XRect(44,797,w-88,16),XStringFormats.TopRight);
            y=79;
        }
        void Line(string text,XFont font,XBrush brush,double height)
        {
            foreach(var ln in Wrap(text,font))
            {
                if(y+height>781) Page();
                g.DrawString(ln,font,brush,new XPoint(44,y+font.Size));
                y+=height;
            }
        }
        IEnumerable<string> Wrap(string value,XFont font,double? limit=null)
        {
            foreach(var paragraph in value.Replace("\r\n","\n").Replace('\r','\n').Split('\n'))
                foreach(var line in WrapLine(paragraph,font,limit??w-88))yield return line;
        }
        IEnumerable<string> WrapLine(string value,XFont font,double space)
        {
            var line="";
            foreach(var word in value.Split(' ',StringSplitOptions.RemoveEmptyEntries))
            {
                var combined=line.Length==0?word:$"{line} {word}";
                if(g.MeasureString(combined,font).Width<=space){line=combined;continue;}
                if(line.Length>0)yield return line;
                line="";
                foreach(var character in word)
                {
                    if(line.Length>0&&g.MeasureString(line+character,font).Width>space){yield return line;line="";}
                    line+=character;
                }
            }
            if(line.Length>0) yield return line;
        }
        void Block(string label,IEnumerable<string> lines)
        {
            if(y>728) Page();
            Line(label,section,red,22);
            foreach(var text in lines) Line(text,body,ink,16);
            y+=13;
        }
        void DrawSection(ReportSection item,bool showGraph)
        {
            var heading=Wrap(item.Title,section).Count()*22+item.Notes.Sum(n=>Wrap(n,body).Count()*16)+13;
            var firstBlock=showGraph&&item.Graph is { Values.Length:>0 } graphToKeep?graphToKeep.Values.Length*30+42:
                item.Table is { Rows.Length:>0 } keep?27+Math.Min(630,RowLines(keep.Rows[0],Widths(keep.Headers.Length))*rowSpacing+rowPadding):0;
            if(y>79&&y+heading+firstBlock>781)Page();
            Block(item.Title,item.Notes);
            if(showGraph&&item.Graph is { Values.Length:>0 } graph) DrawGraph(graph);
            if(item.Table is { Rows.Length:>0 } table) GradeTable(table);
        }
        void DrawGraph(ReportGraph graph)
        {
            double height=graph.Values.Length*30+42;
            if(y+height>781)Page();
            double start=44, width=w-88;
            g.DrawRoundedRectangle(bg,new XRect(start,y,width,height-10),new XSize(7,7));
            g.DrawString($"Escala: 0 a {graph.Maximum:0.##} {graph.Unit}",small,gray,new XPoint(start+11,y+16));
            for(int i=0;i<graph.Values.Length;i++)
            {
                var bar=graph.Values[i];var top=y+25+i*30;
                var label=Wrap(bar.Label,small,225).FirstOrDefault()??"";
                if(label.Length<bar.Label.Length)label+="…";
                g.DrawString(label,small,ink,new XPoint(start+11,top+8));
                var amount=ReportContent.Num(bar.Value);
                g.DrawString(amount,small,ink,new XRect(start+11,top-1,width-22,15),XStringFormats.TopRight);
                g.DrawRectangle(new XSolidBrush(XColor.FromArgb(236,226,224)),start+11,top+13,width-22,6);
                var fill=(width-22)*(double)Math.Clamp(bar.Value/graph.Maximum,0,1);
                if(fill>0)g.DrawRectangle(bar.Series==1?gold:red,start+11,top+13,fill,6);
            }
            y+=height;
        }
        double[] Widths(int columns)
        {
            double[] fractions=columns switch
            {
                2=>studyReport?[.155,.845]:[.19,.81],3=>[.36,.26,.38],4=>[.38,.19,.18,.25],
                6=>[.29,.14,.11,.15,.13,.18],_=>Enumerable.Repeat(1d/columns,columns).ToArray()
            };
            return fractions.Select(f=>(w-88)*f).ToArray();
        }
        int RowLines(string[] row,double[] widths)=>Math.Max(1,row.Select((value,i)=>Wrap(value,small,widths[i]-9).Count()).Max());
        void GradeTable(ReportGrades grades)
        {
            var widths=Widths(grades.Headers.Length);
            void Header()
            {
                const int headerHeight=27;
                g.DrawRectangle(bg,44,y,w-88,headerHeight);
                double x=48;
                for(int i=0;i<grades.Headers.Length;i++)
                {
                    var lines=Wrap(grades.Headers[i],small,widths[i]-9).ToArray();
                    for(int j=0;j<lines.Length;j++)g.DrawString(lines[j],small,red,new XPoint(x,y+11+j*10));
                    x+=widths[i];
                }
                y+=headerHeight;
            }
            if(y+45>781) Page();
            Header();
            for(int index=0;index<grades.Rows.Length;index++)
            {
                var row=grades.Rows[index];
                var cells=row.Select((value,i)=>Wrap(value,small,widths[i]-9).ToArray()).ToArray();
                var total=Math.Max(1,cells.Max(x=>x.Length));
                var offset=0;
                var rowHeight=total*rowSpacing+rowPadding;
                if(rowHeight<=670&&y+rowHeight>781){Page();Header();}
                while(offset<total)
                {
                    if(y+Math.Min(total-offset,4)*rowSpacing+rowPadding>781){Page();Header();}
                    int visible=Math.Min(total-offset,(int)((781-y-rowPadding)/rowSpacing));
                    var height=visible*rowSpacing+rowPadding;
                    if(index%2==1)g.DrawRectangle(bg,44,y,w-88,height);
                    double x=48;
                    for(int i=0;i<cells.Length;i++)
                    {
                        for(int j=0;j<visible&&offset+j<cells[i].Length;j++)g.DrawString(cells[i][offset+j],small,ink,new XPoint(x,y+rowSpacing+j*rowSpacing));
                        x+=widths[i];
                    }
                    y+=height;
                    offset+=visible;
                    g.DrawLine(new XPen(XColor.FromArgb(236,229,229)),44,y,w-44,y);
                }
            }
            y+=16;
        }
    }

    private sealed class ReportFonts : IFontResolver
    {
        public byte[] GetFont(string face)
        {
            var root=Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
            string[] choices= face=="bold"
                ? [Path.Combine(root,"arialbd.ttf"),"/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf"]
                : [Path.Combine(root,"arial.ttf"),"/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf"];
            return File.ReadAllBytes(choices.FirstOrDefault(File.Exists)??throw new InvalidOperationException("Instala la tipografía DejaVu Sans para exportar PDF."));
        }
        public FontResolverInfo ResolveTypeface(string familyName,bool isBold,bool isItalic) => new(isBold?"bold":"regular");
    }
}
