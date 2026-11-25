using Utaia.Application;
using Utaia.Domain;
using Utaia.Infrastructure;
using Xunit;

namespace Utaia.Tests;

public sealed class AnalyticsTests
{
    private static readonly StudentRow Student = new(1, "Estudiante ficticio", "P-1", true, false);
    private static readonly DateTime Now = new(2026, 11, 25, 0, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(0, 20, 0)]
    [InlineData(10, 20, 5)]
    [InlineData(20, 20, 10)]
    public void NormalizesWithoutConvertingZeroToNull(int grade, int maximum, int expected)
        => Assert.Equal(expected, Analytics.Normalize(new Activity { Max=maximum }, grade));

    [Fact]
    public void AbsentQualitativeAndInvalidGradesStayOutOfAverage()
    {
        Assert.Null(Analytics.Normalize(new Activity { Max=20 }, null));
        Assert.Null(Analytics.Normalize(new Activity { Max=10 }, 13));
        Assert.Null(Analytics.Normalize(new Activity { Max=3, ScaleType="qualitative" }, 1));
        Assert.Equal(5, Analytics.Normalize(new Activity { Min=1, Max=5 }, 3));
    }

    [Fact]
    public void WeightsAndOfficialTotalAreSeparated()
    {
        var data=Dataset([new() {Id=11,Max=10,Weight=1},new(){Id=12,Max=20,Weight=3},
            new(){Id=13,Max=100,OfficialTotal=true},new(){Id=14,Max=10,Weight=2}],
            [new(){ActivityId=11,Grade=0},new(){ActivityId=12,Grade=20},new(){ActivityId=13,Grade=100}]);
        Assert.Equal(7.5m,Analytics.Average(data,Student));
        var metric=Analytics.Metrics(data,0);
        Assert.Equal(1,metric.Graded);
        Assert.Equal(2,metric.Evaluated);
        Assert.Equal(1,metric.Distribution.Sum(x=>x.Count));
    }

    [Fact]
    public void CompletionUsesKnownRecordsAsDenominator()
    {
        var data=Dataset([new(){Id=11,Max=10,TrackCompletion=true},new(){Id=12,Max=10,TrackCompletion=true},
            new(){Id=13,TrackCompletion=true}],[new(){ActivityId=11,Complete=true},new(){ActivityId=12,Complete=false}]);
        var metric=Analytics.Metrics(data,0);
        Assert.Equal(50,metric.Progress);
        Assert.Equal(2,metric.CompletionCoverage);
        Assert.Equal(3,metric.CompletionExpected);
        Assert.Null(metric.Average);
        Assert.Empty(metric.Distribution);
    }

    [Fact]
    public void ActivityStatesRequireExplicitEvidence()
    {
        Assert.Equal("No disponible",Analytics.ActivityState(null));
        Assert.Equal("Sin entrega",Analytics.ActivityState(new ActivityRecord { Submitted=false }));
        Assert.Equal("Pendiente de calificar",Analytics.ActivityState(new ActivityRecord { Submitted=true,GradeKnown=true,Complete=true }));
        Assert.Equal("Completada",Analytics.ActivityState(new ActivityRecord { Submitted=true,GradeKnown=true,Grade=0,Complete=true }));
        Assert.Equal("Entregada",Analytics.ActivityState(new ActivityRecord { Submitted=true }));
    }

    [Fact]
    public void AlertEngineProducesOnlyExpectedSignals()
    {
        var earlier=Now.AddDays(-20);
        var due=Now.AddDays(-5);
        var data=Dataset([new(){Id=11,Name="Evaluación uno",Max=20,Evaluated=earlier,TrackCompletion=true},
            new(){Id=12,Name="Evaluación dos",Max=10,Evaluated=due,TrackCompletion=true},
            new(){Id=13,Name="Entrega",Due=due,TrackCompletion=true}],
            [new(){ActivityId=11,Grade=18,Complete=true},new(){ActivityId=12,Grade=5,Complete=false},
             new(){ActivityId=13,Submitted=false,Complete=false}]);
        var rows=AlertEngine.EvaluateStudent(data,Student,[
            new(){Kind="descenso",Threshold=2},new(){Kind="atraso",Threshold=2},new(){Kind="finalizacion",Threshold=50}],Now).ToArray();
        Assert.Equal(new[]{"descenso","atraso","finalizacion"},rows.Select(x=>x.Kind));
        Assert.Equal(4,rows[0].Observed);
        Assert.Equal(5,rows[1].Observed);
        Assert.Equal(33.33m,rows[2].Observed);
        Assert.Equal(2,Json.Read<EvidenceValue[]>(rows[0].Evidence)!.Length);
        Assert.Empty(AlertEngine.EvaluateStudent(Dataset([new(){Id=11,Due=due,TrackCompletion=true}],[]),Student,
            [new(){Kind="atraso",Threshold=2},new(){Kind="finalizacion",Threshold=50}],Now));
    }

    [Fact]
    public void GroupResultDoesNotClassifyInsufficientEvidence()
    {
        var data=Dataset([new(){Id=1,Max=10,Name="Poca cobertura"}],[new(){ActivityId=1,Grade=2}]);
        var group=Assert.Single(Analytics.Group(data,7,2));
        Assert.True(group.Insufficient);
        Assert.False(group.Low);
        Assert.Null(group.Average);
    }

    [Fact]
    public void OnlyAuthorizedMoodlePhotoPathsAreAccepted()
    {
        var origin="https://moodle.example.edu/campus";
        Assert.Equal("/campus/pluginfile.php/12/user/icon/boost/f1",
            MoodleClient.PhotoPath(origin,origin+"/pluginfile.php/12/user/icon/boost/f1?rev=5"));
        Assert.Equal("",MoodleClient.PhotoPath(origin,"https://otro.example.edu/pluginfile.php/12/user/icon/boost/f1"));
        Assert.Equal("",MoodleClient.PhotoPath(origin,origin+"/pluginfile.php/55/mod_resource/content/1/file"));
    }

    private static CourseData Dataset(Activity[] activities,ActivityRecord[] records)=>new()
    {
        Course=new(){Id=1,Synced=Now},
        Students=[Student],Activities=activities,Records=records.ToDictionary(x=>(x.ActivityId,Student.Id))
    };
}
