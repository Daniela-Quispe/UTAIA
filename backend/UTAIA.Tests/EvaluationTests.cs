using Utaia.Application;
using Utaia.Domain;
using Xunit;

namespace Utaia.Tests;

public sealed class EvaluationTests
{
    [Fact]
    public void UsesMoodleContributionOnceAndCalculatesFinal()
    {
        var data=Fixture();
        var score=Evaluation.Individual(data,data.Students.Single())!;
        Assert.Equal(7.50m,score.Parts[0].Score);
        Assert.Equal(8.50m,score.Parts[1].Score);
        Assert.Equal(8.00m,score.Final);
        Assert.Equal(1.5m,score.Parts[0].Components[1].Items[0].Contribution);
        Assert.Equal(1.5m,score.Parts[0].Components[1].Items[0].Points);
        Assert.Equal(9.50m,Evaluation.Group(data,8.50m).Single().RequiredSecond);
    }

    [Fact]
    public void AConfirmedZeroCountsButAnUnmarkedSubmissionDoesNot()
    {
        var data=Fixture();
        data.Records[(1,1)].Grade=0;
        data.Records[(2,1)].Grade=null;
        data.Records[(2,1)].Submitted=true;
        data.Records[(2,1)].Complete=true;
        var score=Evaluation.Individual(data,data.Students.Single())!;
        Assert.Null(score.Parts[0].Score);
        Assert.Null(score.Final);
        var exams=score.Parts[0].Components[0].Items;
        Assert.Equal("Calificada",exams[0].State);
        Assert.Equal(0m,exams[0].Points);
        Assert.Equal("Pendiente de calificar",exams[1].State);
        Assert.Null(exams[1].Points);
        Assert.Equal(1,Evaluation.Group(data).Single().Pending);
    }

    [Fact]
    public void ProportionalRescalingKeepsWeightedResultsAndUsesExplicitWeights()
    {
        var data=Fixture();
        var components=data.Evaluation[0].Components;
        var ape=components[1];
        components[1]=ape with {Items=[ape.Items[0] with {Weight=.75m},ape.Items[1] with {Weight=.25m}]};
        var student=data.Students.Single();
        var original=Evaluation.Individual(data,student)!;
        foreach(var activity in data.Activities)
        {
            data.Records[(activity.Id,student.Id)].Grade*=10/activity.Max;
            activity.Max=10;
        }
        var converted=Evaluation.Individual(data,student)!;
        Assert.Equal(original.Final,converted.Final);
        Assert.Equal(original.Parts.Select(p=>Analytics.Round(p.Score!.Value)),converted.Parts.Select(p=>Analytics.Round(p.Score!.Value)));
        var item=converted.Parts[0].Components[1].Items[0];
        Assert.Equal(10m,item.Grade);
        Assert.Equal(10m,item.Max);
        Assert.Equal(2.25m,item.Contribution);
        Assert.Equal(2.25m,item.Points);
        Assert.Equal(75m,item.WeightPercent);
    }

    [Theory]
    [InlineData("ACD",2,2)]
    [InlineData("APE",2,1.5)]
    [InlineData("APE",3,1)]
    [InlineData("AA",2,1.5)]
    [InlineData("AA",3,1)]
    public void EqualWeightWithoutPublishedWeightsUsesTheComponentBudget(string code,int count,double contribution)
    {
        var source=Fixture();
        var parts=source.Evaluation;
        var components=parts[0].Components;
        var index=Array.FindIndex(components,c=>c.Code==code);
        var original=components[index];
        var items=original.Items.Select(i=>i with {Weight=null}).ToList();
        var activities=source.Activities.ToList();
        if(count==3)
        {
            activities.Add(new Activity {Id=13,RemoteKey="mod:13",Name="Actividad tres",Max=10});
            source.Records[(13,1)]=new ActivityRecord {Grade=10,GradeKnown=true};
            items.Add(new EvaluationItem("mod:13",13,null,null));
        }
        foreach(var activity in activities.Where(a=>items.Any(i=>i.Key==a.RemoteKey)))
        {
            activity.Max=10;
            source.Records[(activity.Id,1)].Grade=10;
        }
        components[index]=original with {Items=items.ToArray()};
        var data=new CourseData {Course=source.Course,Students=source.Students,Activities=activities.ToArray(),
            Records=source.Records,Evaluation=parts};
        var result=Evaluation.Individual(data,data.Students.Single())!.Parts[0].Components[index];
        Assert.Equal(original.Max,result.Score);
        Assert.All(result.Items,i=>Assert.Equal((decimal)contribution,i.Contribution));
    }

    private static CourseData Fixture()
    {
        decimal[] scores=[1.5m,1.5m,10m,1m,.5m,1.5m,1.75m,1.75m,10m,1m,1m,1.5m];
        var activities=Enumerable.Range(1,12).Select(id=>new Activity
        {
            Id=id,RemoteKey=$"mod:{id}",Name=$"Actividad {id}",Max=id is 3 or 9?10m:id%6 is 1 or 2?2m:1.5m
        }).ToArray();
        var records=activities.ToDictionary(x=>(x.Id,1),x=>new ActivityRecord {Grade=scores[x.Id-1],GradeKnown=true});
        return new CourseData
        {
            Course=new Course(), Students=[new StudentRow(1,"Estudiante ficticio","",true,false)],Activities=activities,Records=records,
            Evaluation=[Part(1),Part(2)]
        };
        static EvaluationPart Part(int number)
        {
            int start=(number-1)*6;
            EvaluationComponent Component(int offset,string code,decimal max) =>
                new(code,code,start+offset,max,Enumerable.Range(start+offset,2).Select(id=>new EvaluationItem($"mod:{id}",id,.5m,null)).ToArray());
            return new(number,$"Parcial {number}",number,10,[Component(1,"ACD",4),Component(3,"APE",3),Component(5,"AA",3)]);
        }
    }
}
