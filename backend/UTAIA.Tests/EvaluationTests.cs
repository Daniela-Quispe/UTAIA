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
