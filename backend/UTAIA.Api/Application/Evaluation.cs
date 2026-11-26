using System.Text.Json;
using Utaia.Domain;
using Utaia.Infrastructure;

namespace Utaia.Application;

public sealed record EvaluationItem(string Key, int MoodleId, decimal? Weight, DateTime? OpensAt);
public sealed record EvaluationComponent(string Code, string Name, int MoodleId, decimal? Max, EvaluationItem[] Items);
public sealed record EvaluationPart(int Number, string Name, int MoodleId, decimal? Max, EvaluationComponent[] Components);
public sealed record GradebookItem(string Key, int Id, decimal? Weight);
public sealed record EvaluationGrade(int Id, string Name, int MoodleId, decimal? Grade, decimal? Max, decimal? Points,
    decimal? Contribution, decimal? Weight, string State, DateTime? Due, string? MoodleLink,
    decimal? FinalPoints, decimal? FinalWeightPercent, decimal? WeightPercent,decimal Min);
public sealed record ComponentScore(string Code, string Name, int MoodleId, decimal? Max, decimal? Score,
    decimal Subtotal, int Graded, int Expected, EvaluationGrade[] Items);
public sealed record PartialScore(int Number, string Name, int MoodleId, decimal? Max, decimal? Score,
    decimal Subtotal, bool Complete, ComponentScore[] Components);
public sealed record EvaluationScore(PartialScore[] Parts, decimal? Final, decimal? Change);
public sealed record EvaluationStudent(int Id, string Name, decimal? First, decimal? Second, decimal? Final,
    decimal? Change, decimal? Progress, int Pending, int Late, decimal? RequiredSecond);

public static class Evaluation
{
    public static EvaluationPart[] ReadTree(JsonElement tree, IReadOnlyDictionary<int, GradebookItem> items,
        IReadOnlyDictionary<int, decimal> totals, IReadOnlyDictionary<string, DateTime> opens)
    {
        var parts = tree.Array("children").Where(x => x.Is("iscategory")).Select(x =>
        {
            var name = MoodleJson.Clean(x.Text("name"), 120);
            var label = name.ToUpperInvariant();
            var number = label.StartsWith("PRIMER PARCIAL") ? 1 : label.StartsWith("SEGUNDO PARCIAL") ? 2 : 0;
            var id = x.Int("id");
            var components = x.Array("children").Where(y => y.Is("iscategory")).Select(y =>
            {
                var title = MoodleJson.Clean(y.Text("name"), 120);
                var key = title.ToUpperInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
                var code = key.Contains("ACD") ? "ACD" : key.Contains("APE") ? "APE" :
                    key.Contains("AA") || title.Contains("AUTÓNOMO", StringComparison.OrdinalIgnoreCase) ? "AA" : "";
                var categoryId = y.Int("id");
                var leaves = y.Array("children").Where(z => !z.Is("iscategory"))
                    .Select(z => items.GetValueOrDefault(z.Int("id"))).OfType<GradebookItem>()
                    .Select(z => new EvaluationItem(z.Key, z.Id, z.Weight, opens.TryGetValue(z.Key, out var date) ? date : null))
                    .ToArray();
                return new EvaluationComponent(code, title, categoryId,
                    totals.TryGetValue(categoryId, out var limit) ? limit : null, leaves);
            }).Where(y => y.Code != "").ToArray();
            return new EvaluationPart(number, name, id, totals.TryGetValue(id, out var limit) ? limit : null, components);
        }).Where(p => p.Number > 0).OrderBy(p => p.Number).ToArray();
        return parts.Select(p => p.Number).Distinct().Count() == parts.Length ? parts : [];
    }

    public static EvaluationScore? Individual(CourseData data, StudentRow student, DateTime? now = null)
    {
        if (data.Evaluation.Length == 0) return null;
        var activities = data.Ordinary.ToDictionary(x => x.RemoteKey);
        var clock = now ?? DateTime.UtcNow;
        var parts = data.Evaluation.Select(part =>
        {
            var components = part.Components.Select(component =>
            {
                var mapped = component.Items.Select(x => (Item: x, Activity: activities.GetValueOrDefault(x.Key)))
                    .Where(x => x.Activity is { Max: > 0 } && x.Activity.ScaleType == "numeric").ToArray();
                bool configured = mapped.Length > 0 && mapped.All(x => x.Item.Weight is >= 0) && mapped.Any(x => x.Item.Weight > 0);
                bool additive = mapped.Length > 0 && component.Max == mapped.Sum(x => x.Activity!.Max - x.Activity.Min);
                bool equalOnTen = mapped.Length == component.Items.Length &&
                    mapped.All(x => x.Item.Weight is null && x.Activity is {Min:0, Max:10}) &&
                    (component.Code, component.Max, mapped.Length) is ("ACD", 4m, 2)
                        or ("APE", 3m, 2 or 3) or ("AA", 3m, 2 or 3);
                var totalWeight = configured ? mapped.Sum(x => x.Item.Weight ?? 0) : 0;
                var grades = mapped.Select(x =>
                {
                    var activity = x.Activity!;
                    var record = data.Record(activity, student);
                    var normalized = Analytics.Normalize(activity, record?.Grade);
                    decimal? contribution = configured ? component.Max * x.Item.Weight / totalWeight :
                        additive ? activity.Max - activity.Min : equalOnTen ? component.Max / mapped.Length : null;
                    decimal? points = normalized * contribution / Analytics.Scale;
                    var state = normalized.HasValue ? "Calificada" : x.Item.OpensAt > clock ? "Todavía no habilitada" :
                        Analytics.ActivityState(record);
                    return new EvaluationGrade(activity.Id, activity.Name, x.Item.MoodleId, record?.Grade, activity.Max,
                        points, contribution, component.Max is > 0 ? contribution / component.Max : null,
                        state, activity.Due, Analytics.ActivityLink(data.Course, activity),
                        points / 2, part.Max is > 0 ? contribution / part.Max * 50 : null,
                        component.Max is > 0 ? contribution / component.Max * 100 : null, activity.Min);
                }).ToArray();
                var expected = grades.Where(x => x.Contribution != 0).ToArray();
                var subtotal = expected.Sum(x => x.Points ?? 0);
                var graded = expected.Count(x => x.Points.HasValue);
                var complete = component.Items.Length == grades.Length && graded > 0 && graded == expected.Length;
                return new ComponentScore(component.Code, component.Name, component.MoodleId, component.Max,
                    complete ? subtotal : null, subtotal, graded, Math.Max(component.Items.Length - grades.Length, 0) + expected.Length, grades);
            }).ToArray();
            var subtotal = components.Sum(x => x.Subtotal);
            var complete = part.Max is > 0 && components.Select(x => x.Code).Distinct().Count() == 3
                && components.Length == 3 && components.All(x => x.Score.HasValue)
                && components.Sum(x => x.Max) == part.Max;
            return new PartialScore(part.Number, part.Name, part.MoodleId, part.Max, complete ? subtotal : null,
                subtotal, complete, components);
        }).ToArray();
        var first = parts.FirstOrDefault(p => p.Number == 1)?.Score;
        var second = parts.FirstOrDefault(p => p.Number == 2)?.Score;
        return new(parts, first.HasValue && second.HasValue ? Analytics.Round((first.Value + second.Value) / 2) : null,
            first.HasValue && second.HasValue ? Analytics.Round(second.Value - first.Value) : null);
    }

    public static EvaluationStudent[] Group(CourseData data, decimal? target = null,
        IReadOnlyDictionary<int,EvaluationScore?>? scores=null) => data.Students.Select(s =>
    {
        var score = scores==null ? Individual(data, s) : scores.GetValueOrDefault(s.Id);
        var first = score?.Parts.FirstOrDefault(p => p.Number == 1)?.Score;
        var second = score?.Parts.FirstOrDefault(p => p.Number == 2)?.Score;
        var tracked = data.Ordinary.Where(a => a.TrackCompletion).Select(a => data.Record(a, s)?.Complete).OfType<bool>().ToArray();
        var pending = 0;
        var late = 0;
        var closed = score?.Parts.SelectMany(p=>p.Components.SelectMany(c=>c.Items))
            .Where(i=>i.State=="Todavía no habilitada").Select(i=>i.Id).ToHashSet()??[];
        foreach (var activity in data.Ordinary)
        {
            var record = data.Record(activity, s);
            if (record?.Grade is not null || closed.Contains(activity.Id)) continue;
            var state=Analytics.ActivityState(record);
            if (state=="Pendiente de calificar") pending++;
            if (state=="Sin entrega")
            {
                pending++;
                if (activity.Due<DateTime.UtcNow) late++;
            }
        }
        return new EvaluationStudent(s.Id,s.Name,first.HasValue ? Analytics.Round(first.Value) : null,
            second.HasValue ? Analytics.Round(second.Value) : null, score?.Final ?? (score == null ? Analytics.Average(data,s) : null),
            score?.Change, tracked.Length == 0 ? null : Analytics.Round(100m * tracked.Count(t => t) / tracked.Length),
            pending, late, target.HasValue && first.HasValue ? Math.Max(0, Analytics.Round(target.Value * 2 - first.Value)) : null);
    }).ToArray();
}
