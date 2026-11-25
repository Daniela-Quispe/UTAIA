using Microsoft.EntityFrameworkCore;
using Utaia.Domain;
using Utaia.Infrastructure;

namespace Utaia.Application;

public sealed record RuleInput(string Kind, decimal Threshold, bool Active);
public sealed record EvidenceValue(int? ActivityId, string Activity, decimal Value, DateTime? Date, string Indicator);
public sealed class AlertEngine(AlertsDb db, Analytics analytics)
{
    public static readonly (string Kind, decimal Value, int Max, string Unit, string Name)[] RuleKinds =
    [
        ("descenso", 2, 10, "puntos / 10", "Descenso en evaluaciones"),
        ("atraso", 2, 365, "días", "Entrega atrasada"),
        ("finalizacion", 55, 100, "%", "Baja finalización"),
        ("promedio", 5, 10, "puntos / 10", "Promedio bajo"),
        ("pendientes", 4, 100, "actividades", "Acumulación de pendientes")
    ];
    public static string RuleName(string kind) => RuleKinds.First(x => x.Kind == kind).Name;
    public async Task<AlertRule[]> Rules(int courseId, CancellationToken ct)
    {
        var rules = await db.Rules.Where(x => x.CourseId == courseId).ToDictionaryAsync(x => x.Kind, ct);
        return RuleKinds.Select(x => rules.GetValueOrDefault(x.Kind) ?? new AlertRule { CourseId = courseId, Kind = x.Kind,
            Threshold = x.Value, Active = x.Kind is not ("promedio" or "pendientes") }).ToArray();
    }
    public async Task SaveRules(int course, RuleInput[] inputs, CancellationToken ct)
    {
        if (inputs.Length == 0 || inputs.Length > RuleKinds.Length || inputs.Select(r => r.Kind).Distinct().Count() != inputs.Length)
            throw new ApiError(400, "Envía un conjunto de reglas válido.");
        var existing = await db.Rules.Where(x => x.CourseId == course).ToDictionaryAsync(x => x.Kind, ct);
        foreach (var input in inputs)
        {
            var def = RuleKinds.FirstOrDefault(x => x.Kind == input.Kind);
            if (def.Kind is null || input.Threshold <= 0 || input.Threshold > def.Max)
                throw new ApiError(400, "El umbral no está dentro del rango de la regla.");
            if (!existing.TryGetValue(input.Kind, out var rule))
            {
                rule = new AlertRule { CourseId = course, Kind = input.Kind };
                db.Rules.Add(rule);
            }
            rule.Active = input.Active;
            rule.Threshold = input.Threshold;
        }
        await db.SaveChangesAsync(ct);
    }
    public async Task<(int Created, string Message)> Evaluate(Course course, CancellationToken ct)
    {
        if (course.Partial || course.Synced is null)
            return (0, "Datos incompletos. Se conserva el historial de alertas y se omite esta evaluación.");
        var data = await analytics.Load(course, ct);
        var rules = (await Rules(course.Id, ct)).Where(r => r.Active).ToArray();
        var previous = await db.Alerts.Where(x => x.CourseId == course.Id).ToDictionaryAsync(x => x.Signature, ct);
        var now = DateTime.UtcNow;
        var candidates = data.Students.SelectMany(s => EvaluateStudent(data, s, rules, now)).ToArray();
        var current = candidates.Select(x => x.Signature).ToHashSet();
        foreach (var item in previous.Values.Where(x => x.State == "Vigente" && !current.Contains(x.Signature)))
            item.State = "Resuelta";
        int created = 0;
        foreach (var item in candidates)
        {
            if (!previous.TryGetValue(item.Signature, out var old))
            {
                db.Alerts.Add(item);
                created++;
            }
            else
            {
                if (old.State == "Resuelta") old.State = "Vigente";
                old.Evidence = item.Evidence;
                old.Threshold = item.Threshold;
                old.Observed = item.Observed;
            }
        }
        await db.SaveChangesAsync(ct);
        return (created, $"{candidates.Length} señales con evidencia.");
    }
    public static IEnumerable<Alert> EvaluateStudent(CourseData data, StudentRow s, AlertRule[] rules, DateTime now)
    {
        var rows = data.Ordinary.Select(a => (A: a, R: data.Record(a,s))).ToArray();
        var future = data.Evaluation.SelectMany(p=>p.Components.SelectMany(c=>c.Items))
            .Where(i=>i.OpensAt>now).Select(i=>i.Key).ToHashSet();
        var grades = rows.Select(x => (x.A, x.R, Grade: Analytics.Normalize(x.A,x.R?.Grade), Date: x.R?.GradedAt ?? x.A.Evaluated ?? x.A.Due))
            .Where(x => x.Grade.HasValue && x.Date.HasValue).OrderBy(x => x.Date).ThenBy(x => x.A.Id).ToArray();
        foreach (var rule in rules)
        {
            if (rule.Kind == "descenso" && grades.Length >= 2 && grades[^2].Grade - grades[^1].Grade >= rule.Threshold)
            {
                var before = grades[^2];
                var recent = grades[^1];
                yield return Create("Diferencia entre evaluaciones", before.Grade!.Value - recent.Grade!.Value,
                    new(recent.A.Id,recent.A.Name,recent.Grade.Value,recent.Date,"Nota reciente"),
                    new(before.A.Id,before.A.Name,before.Grade.Value,before.Date,"Nota anterior"));
            }
            if (rule.Kind == "atraso")
                foreach (var x in rows.Where(x => x.R?.Submitted == false && x.R?.Complete != true && x.R?.Grade == null &&
                    string.IsNullOrEmpty(x.R?.DisplayGrade) && !future.Contains(x.A.RemoteKey) &&
                    x.A.Due is { } d && (decimal)(now - d).TotalDays >= rule.Threshold))
                    yield return Create("Días después de la fecha límite", Math.Floor((decimal)(now - x.A.Due!.Value).TotalDays),
                        new EvidenceValue(x.A.Id,x.A.Name,0,x.A.Due,"Entrega ausente confirmada"));
            if (rule.Kind == "finalizacion")
            {
                var tracked = rows.Where(x => x.A.TrackCompletion && !future.Contains(x.A.RemoteKey) && (x.A.Due == null || x.A.Due <= now)).ToArray();
                if (tracked.Length >= 2 && tracked.All(x => x.R?.Complete != null))
                {
                    var percent = (decimal)tracked.Count(x => x.R!.Complete == true) * 100 / tracked.Length;
                    if (percent < rule.Threshold)
                        yield return Create("Finalización de actividades", percent,
                            new EvidenceValue(null,"Actividades con seguimiento",tracked.Length, data.Course.Synced,"Estados disponibles"));
                }
            }
            if (rule.Kind == "promedio" && grades.Length >= 2 && Analytics.Average(data,s) is { } avg && avg < rule.Threshold)
                yield return Create("Promedio UTAIA", avg, new EvidenceValue(grades[^1].A.Id,grades[^1].A.Name,grades[^1].Grade!.Value,
                    grades[^1].Date,"Evaluación reciente"));
            if (rule.Kind == "pendientes")
            {
                var pending = rows.Where(x => x.R?.Complete == false && x.R?.Grade==null && !future.Contains(x.A.RemoteKey) &&
                    x.A.Due is { } d && d <= now).Take(100).ToArray();
                if (pending.Length >= rule.Threshold)
                    yield return Create("Actividades pendientes", pending.Length, pending.Take(8)
                        .Select(x => new EvidenceValue(x.A.Id,x.A.Name,0,x.A.Due,"Finalización pendiente")).ToArray());
            }

            Alert Create(string indicator, decimal value, params EvidenceValue[] evidence) => new()
            {
                CourseId=data.Course.Id, StudentId=s.Id, Kind=rule.Kind, ActivityId=evidence[0].ActivityId, Activity=evidence[0].Activity,
                Signature=$"{s.Id}:{rule.Kind}:{evidence[0].ActivityId ?? 0}", Date=now, EvidenceDate=evidence[0].Date,
                Indicator=indicator, Observed=Analytics.Round(value), Threshold=rule.Threshold, Evidence=Json.Write(evidence)
            };
        }
    }
}
