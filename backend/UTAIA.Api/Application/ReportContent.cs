using System.Globalization;
using System.Text.Json;
using Utaia.Domain;
using Utaia.Infrastructure;

namespace Utaia.Application;

public sealed record ReportOptions(int? StudentId=null,string? Type=null,int? Part=null,string[]? Sections=null,
    bool? Charts=null,bool? IncludeAi=null,Guid? ExchangeId=null,bool? IncludePhoto=null);
public sealed record ReportIndicator(string Label,string Value,string Coverage);
public sealed record ReportSection(string Code,string Title,string[] Notes,ReportGrades? Table=null,ReportGraph? Graph=null);
public sealed record ReportGraph(string Unit,decimal Maximum,ReportBar[] Values);
public sealed record ReportBar(string Label,decimal Value,int Series=0);
public sealed record ReportEdition(string Type,int? Part,ReportIndicator[] Indicators,ReportSection[] Sections,bool Charts);

public static class ReportContent
{
    private static readonly CultureInfo Spanish=CultureInfo.GetCultureInfo("es-EC");
    public static readonly IReadOnlyDictionary<string,string> Types=new Dictionary<string,string>
    {
        ["curso"]="Informe general del curso",["individual"]="Informe individual",["primer"]="Informe del primer parcial",
        ["segundo"]="Informe del segundo parcial",["comparativo"]="Comparación de ambos parciales",
        ["calificaciones"]="Informe de calificaciones",["progreso"]="Actividades y progreso",["alertas"]="Alertas académicas",
        ["recomendaciones"]="Recomendaciones pedagógicas",["integral"]="Informe académico integral",["asistente"]="Análisis de UTAIA Assistant",
        ["plan-estudio"]="Plan de estudio personalizado",["refuerzo"]="Propuesta individual de refuerzo"
    };
    public static readonly string[] Codes=["calificaciones","estadisticas","progreso","alertas","seguimiento","recomendaciones","analisis"];

    public static ReportOptions Validate(ReportOptions value)
    {
        var type=value.Type??(value.StudentId.HasValue?"individual":"curso");
        if(!Types.ContainsKey(type)||type is "plan-estudio" or "refuerzo"||value.Part is not (null or 1 or 2)||value.StudentId is <=0||
            (value.Sections?.Any(x=>!Codes.Contains(x))??false)||value.Sections?.Length>Codes.Length||
            (type=="individual"&&!value.StudentId.HasValue)||(value.IncludePhoto==true&&!value.StudentId.HasValue)||
            (type=="asistente"&&!value.ExchangeId.HasValue)||
            (value.ExchangeId.HasValue&&type!="asistente"))
            throw new ApiError(400,"Selecciona un tipo de informe, estudiante y secciones válidos.");
        var part=type=="primer"?1:type=="segundo"?2:type=="comparativo"?null:value.Part;
        return value with {Type=type,Part=part};
    }

    public static ReportEdition Build(ReportOptions options,CourseData data,MetricSet metrics,Alert[] signals,Recommendation[] reviewed,
        ActivityResult[] group,JsonElement ai,JsonElement analysis)
    {
        var scores=data.Students.ToDictionary(s=>s.Id,s=>Evaluation.Individual(data,s));
        var students=data.Students.ToDictionary(s=>s.Id);
        var locations=data.Evaluation.SelectMany(p=>p.Components.SelectMany(c=>c.Items.Select(i=>(i.Key,p.Number,c.Code))))
            .GroupBy(x=>x.Key).ToDictionary(x=>x.Key,x=>x.First());
        var activities=data.Ordinary.ToDictionary(a=>a.Id);
        var work=options.Part is int part?new CourseData {Course=data.Course,Students=data.Students,Records=data.Records,
            Activities=data.Activities.Where(a=>locations.TryGetValue(a.RemoteKey,out var location)&&location.Number==part).ToArray(),
            Evaluation=data.Evaluation}:data;
        var results=Evaluation.Group(work,scores:scores);
        var progressDetails=data.Students.ToDictionary(s=>s.Id,s=>Analytics.Timeline(work,s));
        var completion=Analytics.Completion(work);
        var selected=options.Part is int partial ? new[]{partial} : new[]{1,2};
        var configured=data.Evaluation.Length>0;
        var active=signals.Where(a=>a.State=="Vigente").ToArray();
        var resolved=signals.Where(a=>a.State!="Vigente").ToArray();
        var supported=results.Where(s=>s.Late>0||active.Any(a=>a.StudentId==s.Id)).ToArray();
        var averagedFinal=Coverage(configured?"Promedio final disponible":"Promedio disponible",results.Select(x=>x.Final));
        var indicators=new List<ReportIndicator> {new("Estudiantes matriculados",results.Length.ToString(),"Matrículas del alcance seleccionado")};
        foreach(var p in selected)
            if(configured) indicators.Add(Coverage(p==1?"Primer parcial":"Segundo parcial",results.Select(x=>p==1?x.First:x.Second)));
        if(options.Part==null) indicators.Add(averagedFinal);
        indicators.AddRange([
            new("Progreso registrado",completion.Progress is decimal progress?Num(progress)+" %":"Sin datos",$"{completion.Known} de {completion.Expected} registros"),
            new("Actividades completadas",Count(completion.Completed),$"{completion.Known} estados de finalización conocidos"),
            new("Actividades pendientes",results.Sum(x=>x.Pending).ToString(),"Entregas o calificaciones pendientes confirmadas"),
            new("Actividades atrasadas",results.Sum(x=>x.Late).ToString(),"Entregas pendientes con plazo vencido"),
            new("Alertas vigentes",active.Length.ToString(),Quantity(active.Select(x=>x.StudentId).Distinct().Count(),"estudiante","estudiantes")),
            new("Alertas resueltas",resolved.Length.ToString(),"Historial del alcance consultado"),
            new("Estudiantes con notas completas",results.Count(x=>options.Part switch{1=>x.First.HasValue,2=>x.Second.HasValue,_=>configured&&x.Final.HasValue}).ToString(),$"De {results.Length} matriculados"),
            new("Estudiantes para seguimiento",supported.Length.ToString(),"Con alerta vigente o entrega vencida")]);
        var highlights=new List<string>();
        if(configured)
        {
            foreach(var p in selected)
            {
                var covered=indicators.First(i=>i.Label==(p==1?"Primer parcial":"Segundo parcial"));
                highlights.Add($"{covered.Label}: {covered.Value}. Cobertura: {covered.Coverage}.");
            }
            if(options.Part==null) highlights.Add($"{averagedFinal.Label}: {averagedFinal.Value}. Cobertura: {averagedFinal.Coverage}.");
        }
        else highlights.Add($"Promedio disponible: {averagedFinal.Value}. Cobertura: {averagedFinal.Coverage}. El curso no tiene categorías de parciales reconocidas.");
        highlights.Add($"Hay {Quantity(active.Length,"alerta vigente","alertas vigentes")} y {Quantity(supported.Length,"estudiante","estudiantes")} con señales verificadas para seguimiento.");
        if(group.FirstOrDefault(a=>a.Average.HasValue) is { } weakest)
            highlights.Add($"El menor promedio de actividad disponible es {Num(weakest.Average)} de 10 en «{weakest.Name}» ({Quantity(weakest.GradeCount,"nota","notas")}). Conviene revisar la consigna y los resultados con evidencia.");

        var sections=new List<ReportSection>{new("resumen","Resumen ejecutivo",highlights.ToArray())};
        var enabled=options.Sections??(options.Type switch
        {
            "curso"=>["calificaciones","estadisticas","progreso","alertas","recomendaciones"],
            "individual"=>["calificaciones","progreso","seguimiento","alertas","recomendaciones"],
            "primer" or "segundo"=>["calificaciones","estadisticas","progreso"],
            "comparativo"=>["calificaciones","estadisticas"], "calificaciones"=>["calificaciones"],
            "progreso"=>["progreso"],"alertas"=>["alertas","seguimiento"],"recomendaciones"=>["seguimiento","recomendaciones"],
            "asistente"=>["analisis","calificaciones","estadisticas","progreso","alertas","seguimiento","recomendaciones"],
            _=>["calificaciones","estadisticas","progreso","alertas","seguimiento","recomendaciones"]
        });
        if(options.IncludeAi==true&&!enabled.Contains("recomendaciones")) enabled=[..enabled,"recomendaciones"];
        if(enabled.Contains("analisis")&&analysis.ValueKind==JsonValueKind.Object)
        {
            sections.Add(new("analisis","Análisis exportado desde UTAIA Assistant",[analysis.Text("answer"),
                "La consulta corresponde a su propia fecha de evidencia. Las tablas académicas de este informe provienen de la sincronización indicada en el encabezado."]));
            var analysisFacts=analysis.Array("facts").Select(e=>new[]{e.Text("label"),Cell(e.Prop("value")),
                string.Join(" · ",new[]{e.Text("id"),e.Text("source"),e.Text("updated")}.Where(v=>v.Length>0))}).ToArray();
            if(analysisFacts.Length>0) sections.Add(new("analisis","Evidencia citada en la consulta",[],new(["Hecho","Valor","Fuente"],analysisFacts,[])));
            if(analysis.Text("uncertainty") is {Length:>0} limitation) sections.Add(new("analisis","Alcance de la consulta",[limitation]));
            foreach(var table in analysis.Array("tables"))
            {
                var rows=table.Array("rows").Where(r=>r.ValueKind==JsonValueKind.Object).ToArray();
                var fields=rows.SelectMany(r=>r.EnumerateObject()).Select(p=>p.Name).Distinct().ToArray();
                // Transposed layout keeps the captured analysis legible regardless of its number of columns.
                if(rows.Length>0&&fields.Length>0) sections.Add(new("analisis",table.Text("title"),[],
                    new(["Registro","Valores de la consulta"],rows.Select((r,i)=>new[]{(i+1).ToString(),
                        string.Join(" · ",fields.Select(f=>$"{f}: {Cell(r.Prop(f))}"))}).ToArray(),[])));
            }
            foreach(var chart in analysis.Array("charts"))
            {
                var chartValues=chart.Array("series").SelectMany(e=>new[]{
                    (Value:e.Prop("value"),Label:e.Text("label"),Series:0),
                    (Value:e.Prop("comparison"),Label:e.Text("label")+" · segundo parcial",Series:1)})
                    .Where(x=>x.Value.ValueKind==JsonValueKind.Number&&x.Value.TryGetDecimal(out _))
                    .Select(x=>new ReportBar(x.Label,x.Value.GetDecimal(),x.Series)).ToArray();
                var maximum=chart.Prop("maximum").ValueKind==JsonValueKind.Number?chart.Prop("maximum").GetDecimal():
                    chartValues.Select(x=>x.Value).DefaultIfEmpty(1).Max();
                foreach(var page in chartValues.Chunk(12)) sections.Add(new("analisis",chart.Text("title"),[],
                    Graph:new(chart.Text("unit"),Math.Max(maximum,1),page)));
            }
        }
        if(enabled.Contains("calificaciones"))
        {
            foreach(var p in selected.Where(_=>configured))
            {
                var rows=results.Select(s=>{
                    var grade=scores[s.Id]?.Parts.FirstOrDefault(x=>x.Number==p);
                    string Component(string code)=>Num(grade?.Components.FirstOrDefault(c=>c.Code==code)?.Score);
                    return new[]{s.Name,Component("ACD"),Component("APE"),Component("AA"),Num(grade?.Score),grade?.Complete==true?"Completo":"Pendiente"};
                }).ToArray();
                sections.Add(new("calificaciones",p==1?"Calificaciones · Primer parcial":"Calificaciones · Segundo parcial",[],
                    new(["Estudiante","ACD / 4","APE / 3","AA / 3","Parcial / 10","Estado"],rows,[])));
            }
            if(options.Part==null||!configured) sections.Add(new("calificaciones",configured?"Notas finales":"Promedio por estudiante",[],
                new(["Estudiante",configured?"Nota final / 10":"Promedio / 10","Estado"],results.Select(s=>new[]{s.Name,Num(s.Final),s.Final.HasValue?"Disponible":"Pendiente"}).ToArray(),[])));
            if(options.StudentId is int student && scores.GetValueOrDefault(student) is { } individual)
            {
                var relevant=individual.Parts.Where(p=>selected.Contains(p.Number)).ToArray();
                var uniform=relevant.SelectMany(p=>p.Components).SelectMany(c=>c.Items).ToArray();
                var rule=uniform.Length>0&&uniform.All(i=>i is {Min:0,Max:10})?
                    "Aporte al parcial = (nota original de Moodle / 10) × aporte máximo.":
                    "El aporte al parcial usa la posición de la nota entre el mínimo y máximo originales de Moodle.";
                var details=relevant.SelectMany(p=>p.Components.SelectMany(c=>c.Items.Select(i=>new[]{
                    $"P{p.Number} · {c.Code} · {i.Name}",i.Grade.HasValue?$"{Num(i.Grade)} / {Num(i.Max)}":"Pendiente",
                    i.WeightPercent.HasValue?$"{Num(i.WeightPercent)} %":"Sin peso confirmado",i.Points.HasValue?$"{Num(i.Points)} / {Num(i.Contribution)}":"Pendiente",
                    Num(i.FinalPoints),i.State}))).ToArray();
                sections.Add(new("calificaciones","Ponderación de actividades",[rule,"El peso se expresa dentro del componente. El aporte final equivale a la mitad del aporte al parcial."],
                    new(["Actividad","Nota Moodle / escala","Peso","Aporte obtenido / máximo","Aporte final","Estado"],details,[])));
            }
        }
        if(enabled.Contains("estadisticas"))
        {
            var comparison=selected.Select(p=>new {Part=p,Covered=results.Select(x=>p==1?x.First:x.Second).OfType<decimal>().ToArray()})
                .Where(x=>x.Covered.Length>0).Select(x=>new ReportBar($"Parcial {x.Part} ({x.Covered.Length} notas)",Analytics.Round(x.Covered.Average()),x.Part-1)).ToArray();
            if(comparison.Length>0) sections.Add(new("estadisticas","Comparación de promedios por parcial",["Escala de 0 a 10 puntos. Cada promedio incluye solo los parciales completos."],Graph:new("puntos / 10",10,comparison)));
            if(options.Part==null&&metrics.Distribution.Length>0) sections.Add(new("estadisticas","Distribución de calificaciones disponibles",
                ["Cada alumno con nota disponible se cuenta una vez. El último intervalo incluye 10."],Graph:new("estudiantes",Math.Max(1,metrics.Distribution.Max(x=>x.Count)),
                    metrics.Distribution.Select(x=>new ReportBar(x.Range,x.Count)).ToArray())));
            var itemRows=group.Where(x=>x.Average.HasValue).ToArray();
            sections.Add(new("estadisticas","Resultados por actividad",["Promedios grupales normalizados sobre 10, ordenados del menor al mayor."],
                new(["Actividad","Promedio / 10","Notas disponibles"],itemRows.Select(x=>new[]{x.Name,Num(x.Average),x.GradeCount.ToString()}).ToArray(),[]),
                itemRows.Length>0?new("puntos / 10",10,itemRows.Take(6).Select(x=>new ReportBar(x.Name,x.Average!.Value)).ToArray()):null));
        }
        if(enabled.Contains("progreso")) sections.Add(new("progreso","Actividades y avance",["La finalización refleja los registros de Moodle. Las entregas atrasadas tienen una fecha vencida y un estado de no entrega confirmado."],
            new(["Estudiante","Progreso","Pendientes","Atrasadas"],results.Select(s=>new[]{s.Name,s.Progress.HasValue?Num(s.Progress)+" %":"Sin datos",s.Pending.ToString(),s.Late.ToString()}).ToArray(),[])));
        if(enabled.Contains("alertas"))
        {
            sections.Add(AlertSection(active,"Alertas vigentes"));
            sections.Add(AlertSection(resolved,"Alertas resueltas"));
        }
        if(enabled.Contains("seguimiento"))
        {
            var subjects=options.StudentId.HasValue?results:supported;
            foreach(var s in subjects)
            {
                var performance=scores[s.Id]?.Parts.Where(p=>selected.Contains(p.Number)).SelectMany(p=>p.Components
                    .Where(c=>c.Score.HasValue&&c.Max>0).Select(c=>(p.Number,c.Code,Value:c.Score!.Value,Max:c.Max!.Value)))
                    .OrderBy(x=>x.Value/x.Max).ToArray()??[];
                var lines=new List<string>();
                lines.AddRange(selected.Select(p=>$"Parcial {p}: {Num(p==1?s.First:s.Second)} / 10."));
                if(options.Part==null) lines.Add($"Nota final: {Num(s.Final)} / 10.");
                lines.Add($"Progreso: {(s.Progress.HasValue?Num(s.Progress)+" %":"Sin datos")}. Actividades pendientes: {s.Pending}. Atrasadas: {s.Late}.");
                if(performance.Length>1)
                {
                    var low=performance[0];var high=performance[^1];
                    lines.Add($"Mayor resultado relativo: {high.Code} del parcial {high.Number} ({Num(high.Value)} / {Num(high.Max)}). Área para revisar: {low.Code} del parcial {low.Number} ({Num(low.Value)} / {Num(low.Max)}).");
                }
                foreach(var item in progressDetails[s.Id].Where(t=>t.State is "Sin entrega" or "Pendiente de calificar"))
                    lines.Add($"{item.Name}: {item.State}{(item.Due is DateTime due?$" · vence {due:dd/MM/yyyy}":"")}.");
                foreach(var alert in active.Where(a=>a.StudentId==s.Id)) lines.Add($"{AlertEngine.RuleName(alert.Kind)} · {alert.Activity} · {Num(alert.Observed)} {Unit(alert)} · referencia {alert.Id.ToString()[..8]}.");
                sections.Add(new("seguimiento",s.Name,lines.ToArray()));
            }
            if(subjects.Length==0) sections.Add(new("seguimiento","Seguimiento individual",["No hay señales vigentes que justifiquen un análisis individual de seguimiento."]));
        }
        if(enabled.Contains("recomendaciones"))
        {
            var source=ai.ValueKind==JsonValueKind.Object?ai:analysis;
            var cited=source.Array("evidence").Where(e=>e.Text("id").Length>0).GroupBy(e=>e.Text("id")).ToDictionary(e=>e.Key,e=>e.First());
            var proposed=source.Array("recommendations").Select(r=>new[]{r.Text("text"),string.Join(" · ",r.Array("evidence")
                .Where(e=>e.ValueKind==JsonValueKind.String&&cited.ContainsKey(e.GetString()!))
                .Select(e=>{var evidence=cited[e.GetString()!];return $"{e.GetString()} · {evidence.Text("label")} · {Cell(evidence.Prop("value"))}";})),"Propuesta por revisar"})
                .Where(r=>r[0].Length>0&&r[1].Length>0).ToArray();
            var saved=reviewed.Select(r=>new[]{r.Action,$"{r.Activity} · {Cell(Json.Read(r.Evidence))}",r.State});
            var rows=proposed.Concat(saved).ToArray();
            var note=options.IncludeAi==true?(source.Is("modelApplied")?$"Qwen3 priorizó {source.Int("modelPriorities")} de {proposed.Length} propuestas con evidencias verificadas. Todas requieren revisión docente.":
                "Priorización local del modelo no disponible. Las acciones mostradas proceden de evidencias y reglas verificables."):
                "Las propuestas y las decisiones registradas quedan sujetas a revisión docente.";
            sections.Add(new("recomendaciones","Recomendaciones pedagógicas",[note,rows.Length==0?"Puedes solicitar propuestas con UTAIA Assistant desde el módulo de informes.":"Cada recomendación incluye una evidencia verificable."],
                rows.Length>0?new(["Acción","Evidencia","Estado"],rows,[]):null));
        }
        var comparable=results.Select(s=>s.Change).OfType<decimal>().ToArray();
        var trend=options.Part==null&&configured&&comparable.Length>0
            ?$"De {Quantity(comparable.Length,"estudiante con ambos parciales","estudiantes con ambos parciales")}, {comparable.Count(x=>x>0)} mejoraron, {comparable.Count(x=>x<0)} bajaron y {comparable.Count(x=>x==0)} mantuvieron su resultado.":null;
        sections.Add(new("metodo","Conclusiones y metodología",[
            ..new[]{trend}.OfType<string>(),
            $"Fuente: {data.Notice.Source}. Método: {metrics.Method}.",
            configured?"Cada parcial suma ACD, APE y AA. Se respetan los pesos disponibles en Moodle. La nota final promedia ambos parciales completos. Una nota de cero registrada se presenta como cero.":
                "Las notas numéricas se normalizan a la escala de 10. Solo se promedian resultados disponibles.",
            $"Cobertura de finalización: {completion.Known} de {completion.Expected} registros esperados.",
            ..data.Notice.Warnings,"Las alertas describen observaciones académicas. La decisión de seguimiento corresponde al docente."]));
        return new(options.Type!,options.Part,indicators.ToArray(),sections.ToArray(),options.Charts!=false);

        ReportIndicator Coverage(string label,IEnumerable<decimal?> values)
        {
            var known=values.OfType<decimal>().ToArray();
            var coverage=results.Length==0?0:Analytics.Round(100m*known.Length/results.Length);
            return new(label,known.Length>0?Num(Analytics.Round(known.Average()))+" / 10":"Sin datos",$"{known.Length} de {Quantity(results.Length,"estudiante","estudiantes")} ({Num(coverage)} %)");
        }
        ReportSection AlertSection(Alert[] list,string title) => new("alertas",title,list.Length>0?[]:["Sin alertas para este estado en el alcance seleccionado."],
            list.Length==0?null:new(["Estudiante y alerta","Indicador y umbral","Evidencia y fecha"],list.Select(a=>{
                var activity=a.ActivityId is int id?activities.GetValueOrDefault(id):null;
                var location=activity!=null&&locations.TryGetValue(activity.RemoteKey,out var loc)?$" · P{loc.Number} {loc.Code}":"";
                var evidence=Json.Read<EvidenceValue[]>(a.Evidence)??[];
                return new[]{ $"{students[a.StudentId].Name} · {AlertEngine.RuleName(a.Kind)} · {a.Activity}{location} · {a.State}",
                    $"{a.Indicator}: {Num(a.Observed)} {Unit(a)}. Umbral: {Num(a.Threshold)} {Unit(a)}.",
                    $"{a.Date:dd/MM/yyyy} · {a.Id.ToString()[..8]} · "+string.Join(" · ",evidence.Select(e=>$"{e.Activity}: {e.Indicator} ({e.Date:dd/MM/yyyy})"))};
            }).ToArray(),[]));
    }

    public static string Num(decimal? value)=>value?.ToString("0.00",Spanish)??"Pendiente";
    private static string Quantity(int count,string singular,string plural)=>$"{count} {(count==1?singular:plural)}";
    private static string Count(int? value)=>value?.ToString()??"Sin datos";
    private static string Unit(Alert a)=>AlertEngine.RuleKinds.FirstOrDefault(x=>x.Kind==a.Kind).Unit??"";
    private static string Cell(JsonElement value)=>value.ValueKind switch
    {
        JsonValueKind.Object=>string.Join(" · ",value.EnumerateObject().Select(p=>$"{p.Name}: {Cell(p.Value)}")),
        JsonValueKind.Array=>string.Join(", ",value.EnumerateArray().Select(Cell)),
        JsonValueKind.Number when value.TryGetDecimal(out var number)=>Num(number),
        JsonValueKind.Null or JsonValueKind.Undefined=>"Pendiente",
        _=>value.ToString()
    };
}
