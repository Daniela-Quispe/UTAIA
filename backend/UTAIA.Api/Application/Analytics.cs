using Microsoft.EntityFrameworkCore;
using Utaia.Domain;
using Utaia.Infrastructure;

namespace Utaia.Application;

public sealed record StudentRow(int Id, string Name, string AcademicCode, bool Active, bool HasPhoto);
public sealed record AcademicNotice(string Source, DateTime? Synced, bool Partial, bool Stale, string[] Warnings);
public sealed record TrendPoint(DateTime Date, decimal Value, int Count, string Activity);
public sealed record Bucket(string Range, int Count);
public sealed record ActivityResult(int Id, string Name, string Type, decimal? Average, int GradeCount, int? Complete, int CompletionCount,
    int? Pending, int? Ungraded, DateTime? Date, bool Insufficient, bool Low, decimal? ScoreMax);
public sealed record MetricSet(int Students, int Graded, int WithoutGrade, decimal? Average, int Scale, int Evaluated, int Activities,
    decimal? Progress, int? Completed, int? Pending, int CompletionCoverage, int CompletionExpected, int ActiveAlerts,
    Bucket[] Distribution, TrendPoint[] Trend, AcademicNotice Data, string Method);
public sealed record TimelineItem(int Id, string Name, string Type, decimal? Grade, string DisplayGrade, decimal? Max, decimal Min,
    DateTime? Date, DateTime? Due, string State, bool? Complete, bool? Submitted, bool GradeKnown, string ScaleType, string? MoodleLink);

public sealed class CourseData
{
    public required Course Course { get; init; }
    public required StudentRow[] Students { get; init; }
    public required Activity[] Activities { get; init; }
    public required Dictionary<(int Activity, int Student), ActivityRecord> Records { get; init; }
    public EvaluationPart[] Evaluation { get; init; } = [];
    public IEnumerable<Activity> Ordinary => Activities.Where(a => !a.OfficialTotal);
    public ActivityRecord? Record(Activity a, StudentRow s) => Records.GetValueOrDefault((a.Id, s.Id));
    public AcademicNotice Notice => new(Course.Demo ? "Datos ficticios UTAIA" : "Moodle", Course.Synced, Course.Partial,
        Course.Synced is { } sync && sync < DateTime.UtcNow.AddDays(-2), Json.Read<string[]>(Course.ImportWarnings) ?? []);
}

public sealed class Analytics(AcademicDb db)
{
    public const int Scale = 10;
    public static decimal Round(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);
    public static decimal? Normalize(Activity activity, decimal? grade) =>
        activity.ScaleType == "numeric" && activity.Max is { } max && max > activity.Min && grade is { } v
        && v >= activity.Min && v <= max ? (v - activity.Min) * Scale / (max - activity.Min) : null;
    public static string ActivityState(ActivityRecord? r)
    {
        if (r is null) return "No disponible";
        if (r.Submitted == true && r.GradeKnown && r.Grade is null && string.IsNullOrEmpty(r.DisplayGrade)) return "Pendiente de calificar";
        if (r.Complete == true) return "Completada";
        if (r.Submitted == false) return "Sin entrega";
        if (r.Grade is not null || !string.IsNullOrEmpty(r.DisplayGrade)) return "Calificada";
        if (r.Submitted == true) return "Entregada";
        if (r.Complete == false) return "Pendiente";
        return "No disponible";
    }
    public static StudentRow Public(Enrollment enrollment) => new(enrollment.StudentId, enrollment.Student.Name,
        enrollment.Student.AcademicCode, enrollment.Active, enrollment.Student.PhotoPath != "");
    public async Task<CourseData> Load(Course course, CancellationToken ct, int? student = null)
    {
        var enrollments = await db.Enrollments.AsNoTracking().Include(x => x.Student)
            .Where(x => x.CourseId == course.Id && (student == null ? x.Active : x.StudentId == student))
            .OrderBy(x => x.Student.Name).ToArrayAsync(ct);
        var activities = await db.Activities.AsNoTracking().Where(x => x.CourseId == course.Id && x.Available)
            .OrderBy(x => x.Evaluated).ThenBy(x => x.Due).ThenBy(x => x.Id).ToArrayAsync(ct);
        var records = await db.Records.AsNoTracking().Where(r => r.CourseId == course.Id &&
            (student == null ? db.Enrollments.Any(e => e.CourseId == r.CourseId && e.StudentId == r.StudentId && e.Active) : r.StudentId == student))
            .ToDictionaryAsync(r => (r.ActivityId, r.StudentId), ct);
        var layout = await db.Evaluations.AsNoTracking().Where(e => e.CourseId == course.Id).Select(e => e.Layout).SingleOrDefaultAsync(ct);
        return new() { Course = course, Activities = activities, Students = enrollments.Select(Public).ToArray(), Records = records,
            Evaluation = layout == null ? [] : Json.Read<EvaluationPart[]>(layout) ?? [] };
    }
    public static bool UsesWeights(CourseData data)
    {
        var graded = data.Ordinary.Where(x => x.ScaleType == "numeric" && x.Max > x.Min).ToArray();
        return graded.Length > 0 && graded.All(x => x.Weight is >= 0) && graded.Any(x => x.Weight > 0);
    }
    public static decimal? Average(CourseData data, StudentRow student)
    {
        if (data.Evaluation.Length > 0) return Evaluation.Individual(data, student)?.Final;
        var weighted = UsesWeights(data);
        var values = data.Ordinary.Select(a => (Grade: Normalize(a, data.Record(a, student)?.Grade), Weight: weighted ? a.Weight ?? 0 : 1))
            .Where(x => x.Grade.HasValue && x.Weight > 0).ToArray();
        return values.Length == 0 ? null : values.Sum(x => x.Grade!.Value * x.Weight) / values.Sum(x => x.Weight);
    }
    static decimal? Average(IEnumerable<decimal> values)
    {
        var list = values.ToArray();
        return list.Length == 0 ? null : Round(list.Average());
    }
    public static string? ActivityLink(Course c, Activity a) => c.MoodleBase != "" && a.ModuleId is not null &&
        a.Type.All(ch => char.IsAsciiLetterOrDigit(ch) || ch == '_') && a.Type.Length > 0
        ? $"{c.MoodleBase}/mod/{a.Type}/view.php?id={a.ModuleId}" : null;
    public static TimelineItem[] Timeline(CourseData data, StudentRow student) => data.Ordinary.Select(activity =>
    {
        var r = data.Record(activity, student);
        return new TimelineItem(activity.Id, activity.Name, activity.Type, r?.Grade, r?.DisplayGrade ?? "", activity.Max,
            activity.Min, r?.GradedAt ?? activity.Evaluated ?? activity.Due, activity.Due, ActivityState(r), r?.Complete, r?.Submitted,
            r?.GradeKnown ?? false, activity.ScaleType, ActivityLink(data.Course, activity));
    }).OrderBy(x => x.Date is null).ThenBy(x => x.Date).ThenBy(x => x.Id).ToArray();
    public static MetricSet Metrics(CourseData data, int activeAlerts)
    {
        var averages = data.Students.Select(s => Average(data, s)).OfType<decimal>().ToArray();
        var ordinary = data.Ordinary.ToArray();
        var gradeItems = ordinary.Where(a => a.Max > a.Min || a.ScaleType == "qualitative").ToArray();
        var evaluated = gradeItems.Count(a => data.Students.Any(s =>
            data.Record(a, s) is { } record && (record.Grade is not null || record.DisplayGrade != "")));
        var completion = Completion(data);
        var trend = Trend(data, ordinary);
        int[] bounds = [0, 2, 4, 6, 8, 10];
        var distribution = averages.Length == 0 ? [] : bounds.Zip(bounds.Skip(1), (lo, hi) =>
            new Bucket($"{lo}–{hi}", averages.Count(x => x >= lo && (hi == 10 ? x <= hi : x < hi)))).ToArray();
        return new(data.Students.Length, averages.Length, data.Students.Length - averages.Length, Average(averages), Scale, evaluated,
            gradeItems.Length, completion.Progress, completion.Completed, completion.Pending,
            completion.Known, completion.Expected, activeAlerts, distribution, trend, data.Notice,
            data.Evaluation.Length > 0 ? "Promedio de los dos parciales completos" :
            UsesWeights(data) ? "Normalizado a 10, ponderado por peso disponible" : "Normalizado a 10, peso igual por ítem");
    }
    public static (decimal? Progress,int? Completed,int? Pending,int Known,int Expected) Completion(CourseData data)
    {
        var tracked = data.Ordinary.Where(a => a.TrackCompletion).ToArray();
        var recorded = tracked.SelectMany(a => data.Students.Select(s => data.Record(a, s)?.Complete)).OfType<bool>().ToArray();
        var complete = recorded.Count(x => x);
        return (recorded.Length==0?null:Round(100m*complete/recorded.Length),recorded.Length==0?null:complete,
            recorded.Length==0?null:recorded.Length-complete,recorded.Length,tracked.Length*data.Students.Length);
    }
    public static TrendPoint[] Trend(CourseData data, IEnumerable<Activity> items) => items.Select(a =>
    {
        var graded = data.Students.Select(s => data.Record(a,s)).Where(r => r?.Grade is not null).ToArray();
        var normalized = graded.Select(r => Normalize(a,r?.Grade)).OfType<decimal>().ToArray();
        var date = a.Evaluated ?? a.Due ?? graded.Select(r => r?.GradedAt).Max();
        return normalized.Length > 0 && date.HasValue ? new TrendPoint(date.Value, Round(normalized.Average()), normalized.Length, a.Name) : null;
    }).OfType<TrendPoint>().OrderBy(p => p.Date).ToArray();
    public static ActivityResult[] Group(CourseData data, decimal low, int minimum, DateTime? from = null, DateTime? to = null) =>
        data.Ordinary.Where(a => (!from.HasValue || (a.Evaluated ?? a.Due) >= from) &&
            (!to.HasValue || (a.Evaluated ?? a.Due) <= to)).Select(a =>
        {
            var records = data.Students.Select(s => data.Record(a,s)).ToArray();
            var graded = records.Select(r => Normalize(a,r?.Grade)).OfType<decimal>().ToArray();
            var completion = records.Select(x => x?.Complete).OfType<bool>().ToArray();
            var submissions = records.Where(r => r?.Submitted != null).ToArray();
            var insufficient = graded.Length < minimum;
            var average = insufficient ? null : Average(graded);
            return new ActivityResult(a.Id, a.Name, a.Type, average, graded.Length,
                completion.Length == 0 ? null : completion.Count(x => x), completion.Length,
                submissions.Length == 0 ? null : submissions.Count(x => x?.Submitted == false),
                submissions.Length == 0 ? null : submissions.Count(x => ActivityState(x) == "Pendiente de calificar"),
                a.Evaluated ?? a.Due, insufficient, average < low, a.Max);
        }).OrderBy(x => x.Average == null).ThenBy(x => x.Average).ThenBy(x => x.Name).ToArray();
}
