export interface Page<T> { items:T[]; total:number; page:number; size:number }
export interface AuthUser { id:number; name:string; email:string; role:'Administrador'|'Docente'; active:boolean; settings?:{density?:string} }
export interface Course { id:number; name:string; code:string; category:string; period:string; demo:boolean; synced?:string; lastAttempt?:string; partial:boolean; students?:number; moodleLink?:string }
export interface Notice { source:string; synced?:string; partial:boolean; stale:boolean; warnings:string[] }
export interface Student { id:number; name:string; academicCode:string; active:boolean; hasPhoto:boolean }
export interface Trend { date:string; value:number; count:number; activity:string }
export interface Bucket { range:string; count:number }
export interface Metrics { students:number; graded:number; withoutGrade:number; average:number|null; scale:number; evaluated:number; activities:number;
  progress:number|null; completed:number|null; pending:number|null; completionCoverage:number; completionExpected:number; activeAlerts:number;
  distribution:Bucket[]; trend:Trend[]; data:Notice; method:string }
export interface AlertEvidence { activityId?:number; activity:string; value:number; date?:string; indicator:string }
export interface Alert { id:string; studentId:number; student?:string; kind:string; rule:string; state:string; activity:string;
  activityId?:number; indicator:string; observed:number; threshold:number; unit?:string; priority?:string; part?:number; hasPhoto?:boolean;
  date:string; evidenceDate?:string; evidence:AlertEvidence[] }
export interface Rule { kind:string; active:boolean; threshold:number; name:string; unit:string; max:number }
export interface ActivityMetric { id:number; name:string; type:string; average:number|null; gradeCount:number; complete:number|null;
  completionCount:number; pending:number|null; ungraded:number|null; date?:string; insufficient:boolean; low:boolean; scoreMax:number|null }
export interface Activity { id:number; name:string; type:string; due?:string; trackCompletion:boolean; scaleType:string; max:number|null;
  min:number; stats:ActivityMetric; moodleLink?:string }
export interface Grade { studentId:number; student:string; activityId:number; activity:string; grade:number|null; displayGrade:string; max:number|null;
  state:string; date?:string; official:boolean }
export interface Timeline { id:number; name:string; type:string; grade:number|null; displayGrade:string; max:number|null; min:number; date?:string;
  due?:string; state:string; complete:boolean|null; submitted:boolean|null; gradeKnown:boolean; scaleType:string; moodleLink?:string }
export interface EvaluationGrade { id:number; name:string; grade:number|null; min:number; max:number|null; points:number|null; contribution:number|null;
  weight:number|null; weightPercent:number|null; finalWeightPercent:number|null; state:string; moodleLink?:string }
export interface EvaluationScore { final:number|null; change:number|null; parts:{number:number;name:string; max:number|null;score:number|null;subtotal:number;complete:boolean;
  components:{code:string;name:string;max:number|null;score:number|null;graded:number;expected:number;items:EvaluationGrade[]}[]}[] }
export interface EvaluationBook { structured:boolean; group:{first:number|null;second:number|null;final:number|null;firstCount:number;secondCount:number;finalCount:number;students:number;
  components?:{part:number;code:string;max:number|null;average:number|null;count:number}[]};
  details:EvaluationScore|null; students:{id:number;name:string;first:number|null;second:number|null;final:number|null;change:number|null;pending:number;late:number}[];
  activities:{id:number;name:string;part?:number;component?:string;average:number|null;gradeCount:number;pending:number|null;ungraded:number|null}[];data:Notice }
export interface Profile { student:Student; course:Course; average:number|null; scale:number; official?:{grade:number|null;max:number|null}; activities:Timeline[];
  trend:Trend[]; states:Record<string,number>; alerts:Alert[]; recommendations:Recommendation[]; data:Notice; moodleLink?:string; evaluation?:EvaluationScore;
  progress?:number|null; pending?:number; late?:number }
export interface Recommendation { id:string; studentId?:number; activity:string; action:string; objective:string; evidence:{
  activity:string; indicator:string; value:number; unit:string; date:string; source:string; alertId?:string;
  pedagogy?:StudyExercise; references?:StudyEvidence[]; limitation?:string
}; state:string; observations:string; history:{date:string;state:string;by:number;observations:string;action:string}[]; origin:string; date:string }
export interface Group { items:ActivityMetric[]; trend:Trend[]; scale:number; lowThreshold:number; minimumGrades:number; data:Notice; distribution:Bucket[];
  students:number; heatmap:{id:number;name:string;average:number|null;coverage:number;completion:number|null}[] }
export interface Report { id:string; title:string; date:string; studentId?:number }
export interface StudyOptions { kind:'plan'|'analysis'; days:number; minutes:number; instructions:string; component?:string|null }
export interface StudyEvidence { id:string; activity:string; observation:string; component?:string; part?:number;
  grade?:number; max?:number; normalized?:number; description?:string; url?:string; date?:string; status:string;
  feedback?:string; rubric?:string; points?:number; contribution?:number; due?:string; submittedAt?:string; late?:boolean }
export interface StudyIntervention { title:string; context:string; problem:string; why:string; strategy:string; studentSteps:string[];
  teacher:string; resources:string[]; resourceSuggestion?:string; minutes:number; expected:string;
  priority:'Alta'|'Media'|'Baja'; priorityReason:string; coverageOnly?:boolean }
export interface StudyExercise { activity:string; action:string; exercise:string; objective:string; indicator:string; evidence:string[];
  intervention?:StudyIntervention }
export interface StudySession { topic:string; instructions:string; product:string; teacher:string; resources:string[]; resourceSuggestion?:string }
export interface StudyDay { day:number; minutes:number; objective:string; activity:string; check:string; evidence:string[]; session?:StudySession }
export interface StudyText { diagnosis:string; strengths:string[]; difficulties:string[]; topics:string[]; objectives:string[];
  strategies:string[]; outcomes:string[]; followUp:string[]; recommendations:StudyExercise[]; schedule:StudyDay[]; limitation?:string }
export interface StudyReference { id:string; studentId:number; version:number; kind:'plan'|'analysis'; student:string }
export interface StudyProposal { options:StudyOptions; text:StudyText; evidence:StudyEvidence[];source:Notice;modelApplied:boolean;
  generation?:string; model?:string }
export interface StudySummary extends StudyReference { seriesId:string; revision:number; courseId:number; state:string; superseded:boolean;
  created:string; reviewed?:string; teacher:string; days:number; deliveryStatus:string; delivered?:string }
export interface StudyDetail { summary:StudySummary; comments:string; attempted?:string; attempts:number; deliveryError:string;
  document:{course:string;period:string;student:string;teacher:string;proposal:StudyProposal};
  mailbox?:StudyMail }
export interface StudyMail {to:string;subject:string;body:string;html?:string;filename:string;mode:string;messageId?:string}
export interface MailPreview {mode:string;canSend:boolean;reason:string;course:string;student:string;teacher:string;title:string;
  duration:number;hasPhoto:boolean;measured?:string;message:StudyMail;token:string}
export interface MailAttempt {number:number;started:string;finished?:string;mode:string;status:string;detail:string;messageId:string}
export interface MailNotice {id:string;studentId:number;courseId:number;state:string;version:number;superseded:boolean;
  attempts:number;deliveryStatus:string;deliveryError:string;date:string;student:string;course:string;teacher:string;email:string;
  hasPhoto:boolean;mode?:string;hasMessage:boolean;subject:string}
export interface SmtpCheck {started:string;finished?:string;status:string;detail:string}
export interface SmtpState {mode:string;server:string;port:number;security:string;sender:string;credentialsAvailable:boolean;
  requested:boolean;authorized:boolean;testAvailable:boolean;lastCheck?:SmtpCheck}
export interface ReportDetail extends Report { payload:{course:string; period:string; student?:string; generated:string; data:Notice; metrics:Metrics;
  findings:string[]; alerts:string[]; recommendations:string[]; trend:Trend[]; edition?:{type:string;part?:number;charts:boolean;
    indicators:{label:string;value:string;coverage:string}[];sections:{code:string;title:string;notes:string[];
      table?:{headers:string[];rows:string[][]};graph?:{unit:string;maximum:number;values:{label:string;value:number;series:number}[]}}[]}} }
export interface MoodleState { url?:string; name?:string; version?:string; configured:boolean; status:string; checkedAt?:string;
  intervalMinutes:number; functions:string[]; required:string[]; optional:string[] }
export interface SyncRun { id:string; courseId?:number; accountId?:number; started:string; finished?:string; status:string; stage:string;
  processed:number; total:number; created:number; updated:number; skipped:number; students:number; grades:number; durationMs?:number; errors:string[] }
export interface AuditRow { id:number; accountId?:number; user:string; courseId?:number; type:string; result:string; detail:string; durationMs:number; date:string }
export interface AgentHealth { available:boolean; model:string; message:string }
export type Cell = string|number|boolean|null
export interface Evidence { id:string; label:string; value:Cell|Record<string,Cell>; source:string; updated?:string; url?:string }
export interface Answer { answer:string; facts:Evidence[]; inferences:{text:string;evidence:string[]}[];
  recommendations:{text:string;evidence:string[]}[]; uncertainty?:string; sources:{source:string;updated?:string;partial:boolean}[];
  evidence:Evidence[]; tools:{name:string;ok:boolean;durationMs:number;evidenceCount:number}[];
  tables:{title:string;rows:Record<string,Cell>[]}[]; charts:{title:string;unit:string;series:{label:string;value:number|null;comparison?:number|null}[];kind?:'bars'|'line'|'grouped';maximum?:number;legend?:string}[];
  academic?:{intent:string;scope:string;studentIds:number[];part?:number;component?:string};
  model:string; courseId:number; studentId?:number; savedPlans?:StudyReference[]; studyGroup?:StudyProposal[] }
export interface Chat { id:string; courseId:number; studentId?:number; title:string; updated:string }
export interface Message { id:string; question:string; response:Answer; date:string }
