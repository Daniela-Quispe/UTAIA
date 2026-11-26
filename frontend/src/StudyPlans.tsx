import { useState, type FormEvent } from 'react'
import { Link } from 'react-router-dom'
import { BookOpen, CalendarDays, Download, Mail, Search, Sparkles } from 'lucide-react'
import { date, num, params, useApi, write } from './api'
import { Chart, profileLink } from './Academic'
import { gradePoint, PartialBreakdown } from './Evaluation'
import { Avatar, Busy, Card, Dialog, Empty, ErrorBox, Feedback, Loading, Pager, Source, Table, Tag } from './ui'
import type { Course, MailPreview, Page, Profile, Student, StudyDetail, StudyEvidence, StudyExercise, StudyMail, StudyOptions, StudySummary, StudyText } from './types'
import './StudyPlans.css'

export const studyStates=['Pendiente de revisión','Aprobado','Rechazado','Enviado']
const tone=(state:string)=>state==='Aprobado'||state==='Enviado'?'green':state==='Rechazado'?'red':'gold'
const sections=[
  ['strengths','Fortalezas observadas'],['difficulties','Dificultades observadas'],['topics','Temas prioritarios'],
  ['objectives','Objetivos de aprendizaje'],['strategies','Estrategias de recuperación'],['outcomes','Resultados esperados'],
  ['followUp','Criterios de seguimiento']
] as const

function LearnerSummary({profile}: {profile:Profile}) {
  const {student,course,evaluation,progress,pending,late}=profile
  const numbers=[
    ['Primer parcial',gradePoint(evaluation?.parts.find(p=>p.number===1)?.score)],
    ['Segundo parcial',gradePoint(evaluation?.parts.find(p=>p.number===2)?.score)],
    ['Nota final',gradePoint(evaluation?.final)],
    ['Progreso',progress==null?'Sin datos':num(progress)+' %'],
    ['Pendientes',pending??'Sin datos'],['Atrasadas',late??'Sin datos']
  ]
  const notOpen=new Set(evaluation?.parts.flatMap(p=>p.components.flatMap(c=>c.items.filter(i=>i.state==='Todavía no habilitada').map(i=>i.id)))??[])
  const toReview=profile.activities.filter(a=>!notOpen.has(a.id)&&['Sin entrega','Pendiente de calificar','Pendiente'].includes(a.state))
  return <Card>
    <div className="study-person"><Avatar name={student.name} src={student.hasPhoto?'/api/cursos/'+course.id+'/estudiantes/'+student.id+'/foto':undefined} large/>
      <div><h2>{student.name}</h2><p>{course.name}</p></div>
      <Link className="button secondary" to={profileLink(course.id,student.id)}><BookOpen size={16}/>Perfil completo</Link>
    </div>
    <div className="study-metrics">{numbers.map(([label,value])=><div key={label}><span>{label}</span><strong>{value}</strong></div>)}</div>
    <Source data={profile.data}/>
    {evaluation&&<details className="study-detail"><summary>ACD, APE, aprendizaje autónomo y actividades</summary><PartialBreakdown score={evaluation}/></details>}
    <details className="study-detail"><summary>Actividades pendientes y atrasadas ({toReview.length})</summary>
      {toReview.length?<ul>{toReview.map(a=><li key={a.id}>{a.moodleLink?<a href={a.moodleLink} target="_blank" rel="noreferrer">{a.name}</a>:a.name}
        {' · '}{a.state==='Sin entrega'&&a.due&&new Date(a.due).getTime()<Date.now()?'Atrasada':a.state}
        {a.due&&' · '+date(a.due)}</li>)}</ul>:<p>Sin actividades pendientes registradas.</p>}
    </details>
    <details className="study-detail"><summary>Evolución del rendimiento</summary><Chart data={profile.trend} id="study-performance"/></details>
    <details className="study-detail"><summary>Alertas académicas ({profile.alerts.length})</summary>
      {profile.alerts.length?<ul>{profile.alerts.map(a=><li key={a.id}>{a.rule} · {a.activity} · {a.state}</li>)}</ul>:<p>Sin alertas registradas.</p>}
    </details>
  </Card>
}

export function StudyWorkspace({course,student,selectStudent,plan,selectPlan}:{
  course?:Course;student?:number;selectStudent:(id:number)=>void;plan?:string;selectPlan:(id?:string)=>void
}) {
  const [query,setQuery]=useState(''),[studentPage,setStudentPage]=useState(1)
  const [filter,setFilter]=useState(''),[page,setPage]=useState(1)
  const [generating,setGenerating]=useState(false),[error,setError]=useState<unknown>()
  const prefix=course?'/cursos/'+course.id:undefined
  const roster=useApi<Page<Student>>(prefix?prefix+'/estudiantes'+params({q:query,state:'activa',page:studentPage,size:8}):undefined)
  const profile=useApi<Profile>(prefix&&student?prefix+'/estudiantes/'+student+'/seguimiento':undefined)
  const history=useApi<Page<StudySummary>>(prefix?prefix+'/planes'+params({studentId:student,state:filter,page,size:10}):undefined)
  async function generate(options:StudyOptions){
    if(!prefix||!student)return
    setGenerating(true);setError(undefined)
    try{const result=await write<StudyDetail>(prefix+'/planes','POST',{studentId:student,options})
      selectPlan(result.summary.id);await history.refetch()
    }catch(e){setError(e)}finally{setGenerating(false)}
  }
  return <div className="study-workspace">
    <div className="study-dashboard">
      <Card title="Estudiantes matriculados">
        <label className="search-field"><Search size={17}/><input aria-label="Buscar estudiante" value={query} placeholder="Buscar por nombre"
          onChange={e=>{setQuery(e.target.value);setStudentPage(1)}}/></label>
        {roster.isError?<ErrorBox error={roster.error}/>:course&&roster.isPending?<Loading/>:
          roster.data?.items.length?<ul className="study-roster">{roster.data.items.map(s=><li key={s.id}>
            <button type="button" aria-pressed={student===s.id} onClick={()=>{selectStudent(s.id);setPage(1)}}>
              <Avatar name={s.name} src={s.hasPhoto?'/api'+prefix+'/estudiantes/'+s.id+'/foto':undefined}/>
              <span>{s.name}</span>
            </button>
          </li>)}</ul>:<Empty title="Sin estudiantes en la búsqueda"/>}
        {roster.data&&<Pager page={studentPage} size={roster.data.size} total={roster.data.total} set={setStudentPage}/>}
      </Card>
      <div className="study-overview">{student?profile.isPending?<Loading/>:profile.isError?<ErrorBox error={profile.error}/>:
        <LearnerSummary profile={profile.data}/>:<Card><Empty title="Selecciona un estudiante" message="El perfil académico sirve de base para las propuestas individuales."/></Card>}
        {student&&<Card title="Preparar propuesta"><form key={student} onSubmit={event=>{
          event.preventDefault()
          const button=(event.nativeEvent as SubmitEvent).submitter as HTMLButtonElement|null
          void generate(readSettings(event.currentTarget,button?.value==='analysis'?'analysis':'plan'))
        }}>
          <StudySettings options={{kind:'plan',days:7,minutes:30,instructions:''}}/>
          <div className="study-actions">
            <button type="submit" value="analysis" className="button secondary" disabled={generating||!profile.data}><Sparkles size={16}/>Generar recomendaciones personalizadas</button>
            <button type="submit" value="plan" className="button primary" disabled={generating||!profile.data}><CalendarDays size={16}/>Generar plan de estudio personalizado</button>
          </div>
          {generating&&<p role="status"><Busy>Consultando evidencias y preparando la propuesta</Busy></p>}
          {error!==undefined&&<ErrorBox error={error}/>}
        </form></Card>}
      </div>
    </div>
    <Card title="Historial de planes y propuestas" actions={<select aria-label="Estado del plan" value={filter}
      onChange={e=>{setFilter(e.target.value);setPage(1)}}><option value="">Todos los estados</option>{studyStates.map(s=><option key={s}>{s}</option>)}</select>}>
      {!prefix?<Empty title="Selecciona un curso"/>:history.isPending?<Loading/>:history.isError?<ErrorBox error={history.error}/>:
        history.data?.items.length?<><Table head={['Estudiante','Propuesta','Versión','Estado','Generación','']} >{history.data.items.map(row=><tr key={row.id}>
          <td>{row.student}</td><td>{row.kind==='plan'?'Plan de estudio':'Refuerzo individual'}</td>
          <td>{row.version}{row.superseded&&<small>Histórica</small>}</td><td><Tag tone={tone(row.state)}>{row.state}</Tag></td><td>{date(row.created,true)}</td>
          <td><button type="button" className="button subtle" onClick={()=>selectPlan(row.id)}>Ver versión {row.version}</button></td>
        </tr>)}</Table><Pager page={page} size={history.data.size} total={history.data.total} set={setPage}/></>:<Empty title="Aún no hay propuestas guardadas"/>}
    </Card>
    {plan&&<PlanDialog key={plan} id={plan} onClose={()=>selectPlan(undefined)} changed={async next=>{selectPlan(next);await history.refetch()}}/>}
  </div>
}

function readSettings(form:HTMLFormElement,kind:StudyOptions['kind']):StudyOptions {
  const fields=new FormData(form)
  return {kind,days:Number(fields.get('days')),minutes:Number(fields.get('minutes')),
    instructions:String(fields.get('instructions')??''),component:String(fields.get('component')??'')||null}
}

function StudySettings({options}: {options:StudyOptions}) {
  return <div className="study-settings">
    <label>Duración<select aria-label="Duración" name="days" defaultValue={options.days}>
      {[7,14,21,28].map((d,i)=><option value={d} key={d}>{i+1} {i===0?'semana':'semanas'} · {d} días</option>)}
      <optgroup label="Planes breves">{[3,5].map(d=><option value={d} key={d}>{d} días</option>)}</optgroup></select></label>
    <label>Minutos por día<input name="minutes" type="number" min={10} max={120} required defaultValue={options.minutes}/></label>
    <label>Componente<select aria-label="Componente" name="component" defaultValue={options.component??''}>
      <option value="">Todos los componentes</option><option>ACD</option><option>APE</option><option value="AA">Aprendizaje autónomo</option></select></label>
    <label>Instrucciones adicionales<textarea name="instructions" rows={2} maxLength={600} defaultValue={options.instructions}/></label>
  </div>
}

export function PlanDialog({id,onClose,changed}: {id:string;onClose:()=>void;changed:(id:string)=>Promise<void>}) {
  const url='/planes/'+id
  const resource=useApi<StudyDetail>(url)
  const item=resource.data
  const [editing,setEditing]=useState<StudyText>(),[regenerate,setRegenerate]=useState<StudyOptions>()
  const [action,setAction]=useState<'Aprobado'|'Rechazado'|'envío'>()
  const [comments,setComments]=useState(''),[busy,setBusy]=useState(false),[error,setError]=useState<unknown>()
  const mailPreview=useApi<MailPreview>(action&&action!=='Rechazado'&&item?.summary.kind==='plan'?
    url+'/correo'+params({revision:item.summary.revision}):undefined)
  async function mutate(path:string,method:string,body:object) {
    setBusy(true);setError(undefined)
    try{
      const response=await write<StudyDetail>(url+path,method,body)
      setEditing(undefined);setRegenerate(undefined);setAction(undefined);setComments('')
      if(response.summary.id===id)await resource.refetch()
      await changed(response.summary.id)
    }catch(e){setError(e)}finally{setBusy(false)}
  }
  const doc=item?.document, info=item?.summary
  return <Dialog title={info?.kind==='analysis'?'Propuesta individual de refuerzo':'Plan de estudio personalizado'} close={onClose}>
    {resource.isPending?<Loading/>:resource.isError?<ErrorBox error={resource.error}/>:item&&doc&&info&&<>
      <div className="study-person"><div><h3>{doc.student}</h3><p>{doc.course} · {doc.teacher}</p></div>
        <Tag tone={tone(info.state)}>{info.state}</Tag>
        <span className="muted">Versión {info.version}{info.superseded?' · histórica':''} · {date(info.created,true)}</span>
      </div>
      <Source data={doc.proposal.source}/>
      {info.reviewed&&<p>Revisión docente · {date(info.reviewed,true)}{item.comments&&' · '+item.comments}</p>}
      {error!==undefined&&<ErrorBox error={error}/>}
      {editing?<StudyEditor value={editing} change={setEditing} save={form=>{
        const fields=new FormData(form)
        const text={...editing,schedule:editing.schedule.map(d=>({...d,minutes:Number(fields.get('minutes-'+d.day))}))}
        for(const [key] of sections)text[key]=text[key].map(line=>line.trim()).filter(Boolean)
        void mutate('','PATCH',{revision:info.revision,text})
      }} busy={busy} close={()=>setEditing(undefined)}/>:
        <PlanPreview item={item}/>}
      {item.deliveryError&&<Feedback>{item.deliveryError}</Feedback>}
      {item.mailbox&&<details className="study-detail"><summary>{item.mailbox.mode==='Simulado'?'Correo simulado':'Mensaje SMTP'} · {info.deliveryStatus}</summary>
        <p><strong>Destinatario</strong> {item.mailbox.to}</p><p><strong>Asunto</strong> {item.mailbox.subject}</p>
        <MessagePreview mail={item.mailbox}/><a className="button secondary" href={'/api'+url+'/adjunto'}><Download size={15}/>Adjunto aprobado</a>
      </details>}
      {!info.superseded&&!editing&&!['En proceso','Incierto'].includes(info.deliveryStatus)&&<div className="study-actions">
        <button type="button" className="button secondary" onClick={()=>{setEditing(doc.proposal.text);setRegenerate(undefined);setAction(undefined)}}>Editar contenido</button>
        <button type="button" className="button secondary" onClick={()=>{setRegenerate(doc.proposal.options);setAction(undefined)}}>Regenerar propuesta</button>
        {info.state===studyStates[0]&&<>
          <button type="button" className="button primary" onClick={()=>{setAction('Aprobado');setRegenerate(undefined)}}>{info.kind==='plan'?'Aprobar plan':'Aprobar propuesta'}</button>
          <button type="button" className="button secondary" onClick={()=>{setAction('Rechazado');setRegenerate(undefined)}}>{info.kind==='plan'?'Rechazar plan':'Rechazar propuesta'}</button>
        </>}
        {info.state==='Aprobado'&&info.kind==='plan'&&<button type="button" className="button primary" onClick={()=>{setAction('envío');setRegenerate(undefined)}}><Mail size={15}/>{info.deliveryStatus==='Fallido'?'Reintentar envío':'Enviar por correo'}</button>}
      </div>}
      {info.deliveryStatus==='Incierto'&&<Feedback>El resultado del envío no se pudo confirmar. Consulta el historial y la cuenta remitente antes de tomar otra acción.</Feedback>}
      {regenerate&&<form className="study-confirm" onSubmit={event=>{
        event.preventDefault();void mutate('/regenerar','POST',{revision:info.revision,options:readSettings(event.currentTarget,regenerate.kind)})
      }}><StudySettings options={regenerate}/>
        <button type="submit" className="button primary" disabled={busy}>Generar nueva versión</button></form>}
      {action&&<form className="study-confirm form" onSubmit={(event:FormEvent<HTMLFormElement>)=>{
        event.preventDefault()
        const send=(event.nativeEvent as SubmitEvent).submitter?.getAttribute('value')==='send'
        if(action==='envío'&&!send||send&&!mailPreview.data?.canSend)return
        void (action==='envío'?mutate('/envio','POST',{revision:info.revision,confirmed:true,token:mailPreview.data?.token}):
          mutate('/revision','POST',{revision:info.revision,decision:action,comments,send,token:send?mailPreview.data?.token:undefined}))
      }}>
        {info.kind==='plan'&&action!=='Rechazado'&&<>
          <h3>{action==='Aprobado'?'Confirmar aprobación del plan':'Confirmar envío del plan aprobado'}</h3>
          {mailPreview.isPending?<Loading/>:mailPreview.isError?<ErrorBox error={mailPreview.error}/>:mailPreview.data&&
            <MailApproval preview={mailPreview.data} path={url} photo={mailPreview.data.hasPhoto?'/api/cursos/'+info.courseId+'/estudiantes/'+info.studentId+'/foto':undefined}/>}
        </>}
        {action!=='envío'&&<label>Comentarios de revisión<textarea aria-label="Comentarios de revisión" value={comments}
          onChange={e=>setComments(e.target.value)} rows={3} maxLength={1200} required={action==='Rechazado'}/></label>}
        <div className="study-actions">
          {action!=='envío'&&<button type="submit" value="review" className={'button '+(info.kind==='plan'&&action==='Aprobado'?'secondary':'primary')} disabled={busy}>
            {action==='Rechazado'?'Confirmar rechazo':info.kind==='plan'?'Aprobar sin enviar':'Confirmar aprobación'}</button>}
          {info.kind==='plan'&&action!=='Rechazado'&&<button type="submit" value="send" className="button primary" disabled={busy||!mailPreview.data?.canSend}>
            {action==='Aprobado'?'Aprobar y enviar por correo':mailPreview.data?.mode==='SMTP'?'Confirmar envío SMTP':'Confirmar envío simulado'}</button>}
          <button type="button" className="button subtle" onClick={()=>setAction(undefined)} disabled={busy}>Cancelar</button></div>
      </form>}
      <div className="study-actions"><a className="button secondary" href={'/api'+url+'/pdf'}><Download size={15}/>Descargar PDF</a>
        {busy&&<span role="status"><Busy>Procesando la solicitud</Busy></span>}</div>
    </>}
  </Dialog>
}

export function MessagePreview({mail}:{mail:StudyMail}) {
  return <>{mail.html?<iframe sandbox="" className="study-mail-frame" title="Vista previa del correo" srcDoc={mail.html}/>:null}
    <details className="study-detail" open={!mail.html}><summary>Versión de texto plano</summary>
      <p className="study-mail">{mail.body}</p></details></>
}

function MailApproval({preview,path,photo}:{preview:MailPreview;path:string;photo?:string}) {
  return <div className="study-mail-approval">
    <div className="study-person"><Avatar name={preview.student} src={photo} large/><div><strong>{preview.student}</strong>
      <p>{preview.message.to||'Correo no disponible en Moodle'}</p>
      {preview.measured&&<small>Sincronización de Moodle · {date(preview.measured,true)}</small>}</div>
      <Tag tone={preview.mode==='SMTP'?'red':'gold'}>{preview.mode==='SMTP'?'Gmail SMTP':'Modo simulado'}</Tag></div>
    <dl className="study-mail-meta"><div><dt>Asignatura</dt><dd>{preview.course}</dd></div><div><dt>Docente responsable</dt><dd>{preview.teacher}</dd></div>
      <div><dt>Plan</dt><dd>{preview.title} · {preview.duration} días</dd></div><div><dt>Asunto</dt><dd>{preview.message.subject}</dd></div></dl>
    {preview.reason&&<Feedback>{preview.reason}</Feedback>}
    <details className="study-detail" open><summary>Vista previa del mensaje</summary><MessagePreview mail={preview.message}/></details>
    <details className="study-detail"><summary>Vista previa del PDF adjunto</summary>
      <a className="button secondary" href={'/api'+path+'/correo/pdf'} target="_blank" rel="noreferrer">Abrir PDF en otra pestaña</a>
      <iframe loading="lazy" className="study-mail-frame study-pdf-frame" title="Vista previa del PDF adjunto" src={'/api'+path+'/correo/pdf'}/>
    </details>
  </div>
}

function ResourceList({ids,evidence,suggestion}:{ids:string[];evidence:StudyEvidence[];suggestion?:string}) {
  const resources=evidence.filter(e=>ids.includes(e.id))
  return resources.length?<ul>{resources.map(e=><li key={e.id}>{e.url?<a href={e.url} target="_blank" rel="noreferrer">{e.activity}</a>:e.activity}
    <small> · Moodle · {e.id}</small></li>)}</ul>:suggestion?<p><strong>Práctica sugerida.</strong> {suggestion}</p>:<p>No se identificó un material de Moodle para esta sesión.</p>
}

function EvidenceRows({evidence}:{evidence:StudyEvidence[]}) {
  return <ul className="study-evidence">{evidence.map(e=><li key={e.id}>
    <strong>{e.id} · {e.activity}</strong><p>{e.observation}{e.grade!=null&&' · '+num(e.grade,2)+' / '+num(e.max,0)}{e.date&&' · '+date(e.date)}</p>
    {e.contribution!=null&&<p>Aporte al parcial {num(e.points,2)} / {num(e.contribution,2)} puntos</p>}
    {e.due&&<p>Vencimiento {date(e.due,true)}{e.submittedAt&&' · Entrega '+date(e.submittedAt,true)}{e.late&&' · Atrasada'}</p>}
    {e.description&&<p>{e.description}</p>}{e.feedback&&<p><strong>Retroalimentación docente.</strong> {e.feedback}</p>}
    {e.rubric&&<p><strong>Rúbrica de Moodle.</strong> {e.rubric}</p>}
    {e.url&&<a href={e.url} target="_blank" rel="noreferrer">Consultar registro en Moodle</a>}
  </li>)}</ul>
}

export function PedagogicalCard({item:r,evidence,expanded=false}:{item:StudyExercise;evidence:StudyEvidence[];expanded?:boolean}) {
  const detail=r.intervention
  if(!detail)return <details className="study-detail" open={expanded}><summary>{r.activity}</summary>
    <p>{r.action}</p><p>{r.exercise}</p><p>{r.objective}</p><p>{r.indicator}</p><small>Evidencias · {r.evidence.join(', ')}</small></details>
  const lead=evidence.find(e=>e.id===r.evidence[0])
  const grade=lead?.normalized==null?lead?.status:((lead.status==='Promedio grupal'?'Promedio ':'')+num(lead.normalized,2)+' / 10')
  return <details className="study-detail study-intervention" open={expanded}>
    <summary><span>{detail.title}<small>{r.activity}{grade&&' · '+grade}</small></span>
      <Tag tone={detail.priority==='Alta'?'red':detail.priority==='Media'?'gold':'gray'}>{detail.priority}</Tag></summary>
    {detail.coverageOnly&&<p className="muted">Verificación de cobertura · El docente confirma el tema antes de proponer la práctica.</p>}
    <div className="study-intervention-grid">
      <div><h4>Contexto académico</h4><p>{detail.context}</p></div>
      <div><h4>Problema identificado</h4><p>{detail.problem}</p></div>
      <div><h4>Por qué se recomienda</h4><p>{detail.why}</p></div>
      <div><h4>Justificación de la prioridad</h4><p>{detail.priorityReason}</p></div>
      <div><h4>En qué consiste</h4><p>{detail.strategy}</p></div>
      <div><h4>Objetivo de aprendizaje</h4><p>{r.objective}</p></div>
      <div><h4>Acciones del estudiante · {detail.minutes} min estimados</h4><ol>{detail.studentSteps.map((s,j)=><li key={j}>
        {s} <small>({Math.floor(detail.minutes/3)+(j<detail.minutes%3?1:0)} min)</small></li>)}</ol></div>
      <div><h4>Acompañamiento docente</h4><p>{detail.teacher}</p></div>
      <div><h4>Recursos de aprendizaje</h4><ResourceList ids={detail.resources} evidence={evidence} suggestion={detail.resourceSuggestion}/></div>
      <div><h4>Resultado esperado</h4><p>{detail.expected}</p><h4>Indicador de seguimiento</h4><p>{r.indicator}</p></div>
    </div>
    <details className="study-detail"><summary>Evidencias de la intervención ({r.evidence.length})</summary>
      <EvidenceRows evidence={evidence.filter(e=>r.evidence.includes(e.id))}/></details>
  </details>
}

function PlanPreview({item}: {item:StudyDetail}) {
  const {text,evidence,generation,model}=item.document.proposal
  const weeks=Array.from({length:Math.ceil(text.schedule.length/7)},(_,i)=>text.schedule.slice(i*7,i*7+7))
  return <div className="study-preview">
    <div className="study-generation"><Tag tone={generation?'green':'gray'}>{generation==='qwen3-edited'?'Qwen3 · edición docente':
      generation==='qwen3'?'Contenido generado con Qwen3':generation==='coverage'?'Verificación de registros':'Formato de generación histórico'}</Tag>
      {model&&<span className="muted">{model}</span>}</div>
    <section><h3>Diagnóstico académico</h3><p>{text.diagnosis}</p>{text.limitation&&<Feedback>{text.limitation}</Feedback>}</section>
    <div className="study-copy">{sections.map(([key,label])=>text[key].length>0&&<section key={key}>
      <h3>{label}</h3><ul>{text[key].map((s,i)=><li key={i}>{s}</li>)}</ul>
    </section>)}</div>
    <section><h3>Recomendaciones personalizadas</h3>{text.recommendations.map((r,i)=><PedagogicalCard key={i} item={r} evidence={evidence} expanded={i===0}/>)}</section>
    {!!weeks.length&&<section><h3>Cronograma de estudio</h3>{weeks.map((sessions,week)=><details className="study-detail study-week" key={week} open={week===0}>
      <summary>Semana {week+1} <small>{sessions.length} sesiones · {sessions.reduce((sum,d)=>sum+d.minutes,0)} min</small></summary>
      <ol className="study-schedule">{sessions.map(d=><li key={d.day}>
      <div><strong>Día {d.day}</strong><small>{d.minutes} min</small></div>
      <div><strong>{d.session?.topic??d.activity}</strong><small>{d.objective}</small>{d.session&&<>
        <p>{d.session.instructions}</p><ResourceList ids={d.session.resources} evidence={evidence} suggestion={d.session.resourceSuggestion}/></>}</div>
      <div>{d.session&&<><strong>Evidencia a presentar</strong><p>{d.session.product}</p></>}<strong>Criterio de evaluación</strong>
        <p>{d.check}</p>{d.session&&<><strong>Seguimiento docente</strong><p>{d.session.teacher}</p></>}
        <small>Registros · {d.evidence.join(', ')}</small></div>
      </li>)}</ol></details>)}</section>}
    <details className="study-detail"><summary>Evidencias y recursos de Moodle ({evidence.length})</summary><EvidenceRows evidence={evidence}/></details>
  </div>
}

function StudyEditor({value,change,save,close,busy}: {
  value:StudyText;change:(text:StudyText)=>void;save:(form:HTMLFormElement)=>void;close:()=>void;busy:boolean
}) {
  return <form className="study-editor form" onSubmit={e=>{e.preventDefault();save(e.currentTarget)}}>
    <p>Los cambios crean una versión pendiente de revisión y conservan las evidencias originales.</p>
    <label>Diagnóstico<textarea aria-label="Diagnóstico" value={value.diagnosis} onChange={e=>change({...value,diagnosis:e.target.value})} required rows={3} maxLength={1000}/></label>
    <label>Limitaciones<textarea value={value.limitation??''} onChange={e=>change({...value,limitation:e.target.value})} rows={2} maxLength={1000}/></label>
    {sections.map(([key,label])=><label key={key}>{label}<textarea rows={3} value={value[key].join('\n')}
      onChange={e=>change({...value,[key]:e.target.value.split('\n')})}/></label>)}
    {value.recommendations.map((r,i)=><fieldset key={i}><legend>Recomendación {i+1} · {r.activity}</legend>
      {(r.intervention?([['objective','Objetivo'],['indicator','Indicador']] as const):
        ([['action','Acción'],['exercise','Ejercicio'],['objective','Objetivo'],['indicator','Indicador']] as const)).map(([key,label])=>
        <label key={key}>{label}<textarea rows={2} required maxLength={650} value={r[key]} onChange={e=>change({...value,
          recommendations:value.recommendations.map((existing,index)=>index===i?{...existing,[key]:e.target.value}:existing)})}/></label>)}
      {r.intervention&&<>
        {([['title','Título'],['strategy','Estrategia'],['teacher','Acompañamiento docente'],['expected','Resultado esperado'],
          ['resourceSuggestion','Práctica sugerida']] as const).map(([key,label])=>
          <label key={key}>{label}<textarea rows={2} maxLength={650} required={key!=='resourceSuggestion'} value={r.intervention?.[key]??''}
            onChange={e=>{const input=e.target.value;change({...value,recommendations:value.recommendations.map((x,n)=>
              n===i&&x.intervention?{...x,intervention:{...x.intervention,[key]:input},action:key==='title'?input:x.action,
                exercise:key==='strategy'?input:x.exercise}:x)})}}/></label>)}
        {r.intervention.studentSteps.map((step,j)=><label key={j}>Acción {j+1}<textarea rows={2} required value={step} maxLength={650}
          onChange={e=>{const input=e.target.value;change({...value,recommendations:value.recommendations.map((x,n)=>
            n===i&&x.intervention?{...x,intervention:{...x.intervention,studentSteps:x.intervention.studentSteps.map((s,k)=>k===j?input:s)}}:x)})}}/></label>)}
      </>}
    </fieldset>)}
    {value.schedule.map((d,i)=><fieldset key={d.day}><legend>Día {d.day}</legend>
      <label>Minutos<input name={'minutes-'+d.day} type="number" min={10} max={120} required defaultValue={d.minutes}/></label>
      {([['objective','Objetivo'],['activity','Actividad'],['check','Comprobación']] as const).map(([key,label])=>
        <label key={key}>{label}<textarea rows={2} required maxLength={650} value={d[key]} onChange={e=>change({...value,
          schedule:value.schedule.map((x,n)=>n===i?{...x,[key]:e.target.value}:x)})}/></label>)}
      {d.session&&([['topic','Tema'],['instructions','Instrucciones'],['product','Evidencia a presentar'],
        ['teacher','Seguimiento docente'],['resourceSuggestion','Práctica sugerida']] as const).map(([key,label])=>
        <label key={key}>{label}<textarea rows={2} maxLength={650} required={key!=='resourceSuggestion'} value={d.session?.[key]??''}
          onChange={e=>{const input=e.target.value;change({...value,schedule:value.schedule.map((x,n)=>
            n===i&&x.session?{...x,session:{...x.session,[key]:input}}:x)})}}/></label>)}
    </fieldset>)}
    <div className="study-actions"><button type="submit" className="button primary" disabled={busy}>Guardar nueva versión</button>
      <button type="button" className="button secondary" onClick={close}>Cancelar edición</button></div>
  </form>
}
