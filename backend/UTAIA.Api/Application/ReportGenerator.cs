using Microsoft.EntityFrameworkCore;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;
using Utaia.Domain;
using Utaia.Infrastructure;

namespace Utaia.Application;

public sealed record ReportPayload(string Course,string Period,string? Student,DateTime Generated,AcademicNotice Data,MetricSet Metrics,
    string[] Findings,string[] Alerts,string[] Recommendations,TrendPoint[] Trend,string? Teacher=null,ReportGrades? Grades=null);
public sealed record ReportGrades(string[] Headers,string[][] Rows,string[] Notes);
public sealed class ReportGenerator(Analytics analytics,AlertsDb alerts,AcademicDb academic,ReportsDb db)
{
    public async Task<Report> Generate(Course c,int? student,CancellationToken ct,string? teacher=null)
    {
        var data=await analytics.Load(c,ct,student);
        var active=alerts.Alerts.Where(x=>x.CourseId==c.Id&&(student==null||x.StudentId==student));
        var metrics=Analytics.Metrics(data,await active.CountAsync(x=>x.State=="Vigente",ct));
        var notices=await active.OrderByDescending(x=>x.Date).Take(12).ToArrayAsync(ct);
        var rec=await academic.Recommendations.Where(x=>x.CourseId==c.Id&&(student==null||x.StudentId==student)&&x.State!="Descartada")
            .OrderByDescending(x=>x.Date).Take(12).ToArrayAsync(ct);
        var group=Analytics.Group(data,7,student.HasValue?1:3);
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
        var snapshot=new ReportPayload(c.Name,c.Period.Length>0?c.Period:"Sin período informado",subject,DateTime.UtcNow,data.Notice,metrics,
            findings,notices.Select(a=>
            {
                var unit=AlertEngine.RuleKinds.First(x=>x.Kind==a.Kind).Unit;
                var evidence=Json.Read<EvidenceValue[]>(a.Evidence)??[];
                return $"{AlertEngine.RuleName(a.Kind)} · {a.Activity} · {a.Observed:0.##} {unit} (umbral {a.Threshold:0.##} {unit}) · {a.State}. "
                    +string.Join(" · ",evidence.Take(3).Select(x=>$"{x.Indicator} · {x.Activity} ({x.Date:dd/MM/yyyy})"));
            }).ToArray(), rec.Select(r=>$"{r.Action} [{r.State}]").ToArray(),metrics.Trend,teacher,grades);
        var item=new Report { CourseId=c.Id, StudentId=student, Title=subject==null?$"Informe de {c.Name}":$"Informe de {subject}",Payload=Json.Write(snapshot) };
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
        using var doc=new PdfDocument();
        doc.Info.Title=report.Title;
        doc.Info.Author="UTAIA · Universidad Técnica de Ambato";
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
        Line("INFORME ACADÉMICO",small,red,18);
        Line(r.Course,title,ink,34);
        if(r.Student!=null) Line(r.Student,section,ink,22);
        Line(r.Period,body,gray,20);
        if(r.Teacher is { Length:>0 }) Line($"Docente o responsable: {r.Teacher}",body,gray,18);
        Line($"Generado {Local(r.Generated)}  |  Datos {Local(r.Data.Synced)}",small,gray,17);
        Line($"Fuente: {r.Data.Source}",small,gray,19);
        if(r.Data.Partial||r.Data.Synced==null)
            Block("Datos incompletos",r.Data.Warnings.Length>0?r.Data.Warnings:["La información del curso aún no está disponible."]);
        if(r.Data.Stale) Line("Última sincronización hace más de dos días.",small,red,20);
        y+=8;
        g.DrawRoundedRectangle(bg,new XRect(44,y,w-88,67),new XSize(10,10));
        var metrics=new[] {("Promedio UTAIA",r.Metrics.Average.HasValue?$"{r.Metrics.Average:0.00} / 10":"Sin datos"),
            ("Estudiantes",r.Metrics.Students.ToString()),("Progreso",r.Metrics.Progress.HasValue?$"{r.Metrics.Progress:0.#} %":"Sin datos"),
            ("Alertas vigentes",r.Metrics.ActiveAlerts.ToString())};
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
            $"{r.Metrics.Method}. Calificaciones disponibles para {r.Metrics.Graded} de {r.Metrics.Students} estudiantes.",
            $"Finalización disponible para {r.Metrics.CompletionCoverage} de {r.Metrics.CompletionExpected} registros esperados.",
            "Los indicadores dependen de los permisos, la cobertura y la fecha de sincronización. Las propuestas requieren revisión docente."
        ]);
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
            g.DrawString($"UTAIA  ·  Analítica académica                                             {pageNumber}",small,gray,new XPoint(44,806));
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
            var line="";
            foreach(var word in value.Replace("\r"," ").Replace("\n"," ").Split(' ',StringSplitOptions.RemoveEmptyEntries))
            {
                var combined=line.Length==0?word:$"{line} {word}";
                if(g.MeasureString(combined,font).Width>(limit??w-88)&&line.Length>0){yield return line; line=word;}
                else line=combined;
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
        void GradeTable(ReportGrades grades)
        {
            double[] fractions=[.38,.19,.18,.25];
            double[] widths=fractions.Select(f=>(w-88)*f).ToArray();
            void Header()
            {
                g.DrawRectangle(bg,44,y,w-88,20);
                double x=48;
                for(int i=0;i<grades.Headers.Length;i++)
                {
                    g.DrawString(grades.Headers[i],small,red,new XPoint(x,y+13));
                    x+=widths[i];
                }
                y+=20;
            }
            if(y+45>781) Page();
            Header();
            foreach(var row in grades.Rows)
            {
                var cells=row.Select((value,i)=>Wrap(value,small,widths[i]-9).ToArray()).ToArray();
                var height=Math.Max(18,cells.Max(x=>x.Length)*12+6);
                if(y+height>781){Page();Header();}
                double x=48;
                for(int i=0;i<cells.Length;i++)
                {
                    for(int j=0;j<cells[i].Length;j++) g.DrawString(cells[i][j],small,ink,new XPoint(x,y+12+j*12));
                    x+=widths[i];
                }
                y+=height;
                g.DrawLine(new XPen(XColor.FromArgb(236,229,229)),44,y,w-44,y);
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
