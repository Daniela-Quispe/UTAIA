import {useState,type FormEvent} from 'react'
import {ArrowRight,Download,Mail,RefreshCw,Server,ShieldCheck} from 'lucide-react'
import {useSearchParams} from 'react-router-dom'
import {useCourse} from './App'
import {date,params,useApi,write} from './api'
import {MessagePreview,PlanDialog,studyStates} from './StudyPlans'
import {Avatar,Busy,Card,Dialog,Empty,ErrorBox,Feedback,Heading,Loading,Pager,Tag} from './ui'
import type {MailAttempt,MailNotice,Page,SmtpCheck,SmtpState,StudyDetail} from './types'
import './Notifications.css'

const delivery=['Pendiente','Aceptado SMTP','Simulado','Fallido','En proceso','Incierto']
const badge=(value:string)=>value==='Aceptado SMTP'||value==='Simulado'?'green':value==='Fallido'||value==='Incierto'?'red':'gold'

export function Notifications(){
  const selection=useCourse(),[search,setSearch]=useSearchParams()
  const [q,setQuery]=useState(''),[state,setState]=useState(''),[status,setStatus]=useState('')
  const [mode,setMode]=useState(''),[from,setFrom]=useState(''),[to,setTo]=useState(''),[page,setPage]=useState(1)
  const [mail,setMail]=useState<MailNotice>()
  const plan=search.get('plan')
  const filterCourse=Number(search.get('curso'))||undefined
  const list=useApi<Page<MailNotice>&{activeMode:string}>('/notificaciones'+params({courseId:filterCourse,
    q:q.trim(),state,delivery:status,mode,from,to,page,size:10}))
  const showPlan=(id?:string)=>setSearch(prev=>{const next=new URLSearchParams(prev);if(id)next.set('plan',id);else next.delete('plan');return next})
  return <>
    <Heading title="Notificaciones" description="Consulta los planes de estudio, los mensajes y el historial de sus envíos."
      actions={<label className="course-picker"><select aria-label="Curso" value={filterCourse??''} onChange={e=>{
        const value=e.target.value
        setSearch(prev=>{const next=new URLSearchParams(prev);if(value)next.set('curso',value);else next.delete('curso');return next})
        setPage(1)
      }}><option value="">Todos mis cursos</option>{selection.courses.map(c=><option key={c.id} value={c.id}>{c.name}</option>)}</select></label>}/>
    <Card>
      <div className="notice-strip"><span className="metric-icon gold"><Mail size={20}/></span><div><h2>Correo de planes de estudio</h2>
        <p>{list.data?.activeMode==='SMTP'?'Gmail puede aceptar mensajes. La recepción se comprueba por separado.':'Los envíos quedan guardados en el buzón local.'}</p></div>
        {list.data&&<Tag tone={list.data.activeMode==='SMTP'?'red':'gold'}>{list.data.activeMode==='SMTP'?'Gmail SMTP':'Modo simulado'}</Tag>}</div>
      <div className="notice-filters">
        <label>Estudiante<input value={q} maxLength={120} onChange={e=>{setQuery(e.target.value);setPage(1)}} placeholder="Buscar estudiante"/></label>
        <label>Estado del plan<select aria-label="Estado del plan" value={state} onChange={e=>{setState(e.target.value);setPage(1)}}><option value="">Todos</option>
          {studyStates.map(s=><option key={s}>{s}</option>)}</select></label>
        <label>Estado del envío<select aria-label="Estado del envío" value={status} onChange={e=>{setStatus(e.target.value);setPage(1)}}><option value="">Todos</option>
          {delivery.map(s=><option key={s} value={s}>{s==='Pendiente'?'Pendiente de envío':s}</option>)}</select></label>
        <label>Modalidad<select aria-label="Modalidad" value={mode} onChange={e=>{setMode(e.target.value);setPage(1)}}><option value="">Todas</option>
          <option>Simulado</option><option>SMTP</option></select></label>
        <label>Desde<input type="date" value={from} onChange={e=>{setFrom(e.target.value);setPage(1)}}/></label>
        <label>Hasta<input type="date" min={from||undefined} value={to} onChange={e=>{setTo(e.target.value);setPage(1)}}/></label>
      </div>
    </Card>
    {list.isError?<ErrorBox error={list.error}/>:list.isPending?<Loading/>:<div className="notice-results">
      {list.data.items.length?list.data.items.map(row=><Card key={row.id}>
        <div className="notice-row">
          <div className="study-person"><Avatar name={row.student} src={row.hasPhoto?'/api/cursos/'+row.courseId+'/estudiantes/'+row.studentId+'/foto':undefined}/>
            <div><h3>{row.student}</h3><p>{row.email||'Correo no disponible'}</p></div></div>
          <div><strong>{row.subject}</strong><small>{row.course} · {row.teacher}</small>
            <small>{date(row.date,true)} · Versión {row.version}{row.superseded?' · histórica':''}</small></div>
          <div className="notice-badges"><Tag>{row.state}</Tag><Tag tone={badge(row.deliveryStatus)}>{row.deliveryStatus}</Tag>
            {row.mode&&<small>{row.mode}</small>}</div>
          <div className="notice-actions">
            <button className="button secondary" onClick={()=>setMail(row)}>Ver notificación <ArrowRight size={15}/></button>
            <a className="button subtle" href={'/api/planes/'+row.id+(row.hasMessage?'/adjunto':'/pdf')}><Download size={15}/>PDF</a>
          </div>
        </div>
      </Card>):<Card><Empty title="Sin notificaciones con estos filtros"/></Card>}
      <Pager page={page} size={list.data.size} total={list.data.total} set={setPage}/>
    </div>}
    {mail&&<NoticeDialog row={mail} close={()=>setMail(undefined)} openPlan={()=>{setMail(undefined);showPlan(mail.id)}}/>}
    {plan&&<PlanDialog key={plan} id={plan} onClose={()=>showPlan()} changed={async id=>{showPlan(id);await list.refetch()}}/>}
  </>
}

function NoticeDialog({row,close,openPlan}:{row:MailNotice;close:()=>void;openPlan:()=>void}){
  const location='/planes/'+row.id
  const detail=useApi<StudyDetail>(location)
  const history=useApi<MailAttempt[]>(location+'/intentos')
  return <Dialog title="Detalle de la notificación" close={close}>
    <p><strong>{row.subject}</strong></p><p>{row.student} · {row.email||'Correo no disponible'} · {row.course}</p>
    {detail.isError?<ErrorBox error={detail.error}/>:detail.data?.mailbox?<MessagePreview mail={detail.data.mailbox}/>:
      detail.isPending?<Loading/>:<p>La notificación todavía no tiene un mensaje guardado. La vista previa está disponible al revisar un plan.</p>}
    {row.deliveryError&&<Feedback>{row.deliveryError}</Feedback>}
    <h3>Historial de intentos</h3>
    {history.isError?<ErrorBox error={history.error}/>:history.isPending?<Loading/>:history.data.length?<ol className="notice-attempts">
      {history.data.map(a=><li key={a.number}><strong>Intento {a.number} · {a.mode}</strong><Tag tone={badge(a.status)}>{a.status}</Tag>
        <small>{date(a.started,true)}{a.finished&&' · '+date(a.finished,true)}</small>{a.detail&&<p>{a.detail}</p>}
        {a.messageId&&<small>Identificador · {a.messageId}</small>}</li>)}</ol>:<p>{row.attempts?'Envío anterior a la incorporación del historial detallado.':'Todavía no hay intentos.'}</p>}
    <div className="study-actions"><button className="button primary" onClick={openPlan}>Abrir plan</button>
      <a className="button secondary" href={'/api'+location+(row.hasMessage?'/adjunto':'/pdf')}><Download size={16}/>Descargar PDF</a></div>
  </Dialog>
}

export function SmtpAdmin(){
  const service=useApi<SmtpState>('/correo/estado')
  const [action,setAction]=useState<'probe'|'test'>(),[error,setError]=useState<unknown>(),[reply,setReply]=useState<SmtpCheck>()
  const [test,setTest]=useState(false),[requestId,setRequestId]=useState('')
  async function run(kind:'probe'|'test',to?:string){
    setError(undefined);setReply(undefined);setAction(kind)
    try{
      const result=await write<SmtpCheck>(kind==='probe'?'/correo/comprobar':'/correo/prueba','POST',
        kind==='test'?{to,confirmed:true,requestId}:undefined)
      setReply(result)
      if(kind==='test')setTest(false)
      await service.refetch()
    }catch(e){setError(e)}finally{setAction(undefined)}
  }
  function submit(event:FormEvent<HTMLFormElement>){
    event.preventDefault()
    const data=new FormData(event.currentTarget)
    if(data.get('confirm')==='on')void run('test',String(data.get('to')??''))
  }
  return <><Heading title="Configuración de correo" description="Comprueba Gmail SMTP y controla las pruebas de envío."/>
    {service.isPending?<Loading/>:service.isError?<ErrorBox error={service.error}/>:<Card>
      <div className="notice-strip"><span className="metric-icon gold"><Server size={20}/></span><div><h2>Gmail SMTP</h2>
        <p>{service.data.server} · {service.data.port} · {service.data.security}</p></div>
        <Tag tone={service.data.mode==='SMTP'?'red':'gold'}>{service.data.mode==='SMTP'?'Gmail SMTP':'Modo simulado'}</Tag></div>
      <dl className="study-mail-meta"><div><dt>Remitente configurado</dt><dd>{service.data.sender||'Sin configurar'}</dd></div>
        <div><dt>Credenciales</dt><dd>{service.data.credentialsAvailable?'Disponibles':'Pendientes de configuración'}</dd></div>
        <div><dt>Última comprobación</dt><dd>{service.data.lastCheck?date(service.data.lastCheck.started,true):'Sin comprobaciones'}</dd></div>
        <div><dt>Estado SMTP</dt><dd>{service.data.lastCheck?.status||'Sin comprobar'}</dd></div></dl>
      {service.data.lastCheck&&<p>{service.data.lastCheck.detail}</p>}
      {service.data.requested&&service.data.mode!=='SMTP'&&<Feedback>El modo Gmail requiere credenciales disponibles y habilitación expresa en el entorno.</Feedback>}
      {error!==undefined&&<ErrorBox error={error}/>}{reply&&<Feedback>{reply.status} · {reply.detail}</Feedback>}
      <div className="study-actions"><button className="button primary" disabled={!!action} onClick={()=>void run('probe')}>
        {action==='probe'?<Busy>Comprobando conexión</Busy>:<><RefreshCw size={16}/>Probar conexión SMTP</>}</button>
        <button className="button secondary" disabled={!service.data.testAvailable||!!action}
          onClick={()=>{setRequestId(crypto.randomUUID());setTest(true)}}><ShieldCheck size={16}/>Enviar correo de prueba</button></div>
      {test&&<form className="study-confirm form" onSubmit={submit}>
        <label>Dirección autorizada<input type="email" name="to" required/></label>
        <label className="tick"><input type="checkbox" name="confirm" required/>Autorizo el envío de un correo real de prueba a esta dirección.</label>
        <div className="study-actions"><button type="submit" className="button primary" disabled={!!action}>Confirmar correo de prueba</button>
          <button type="button" className="button subtle" disabled={!!action} onClick={()=>setTest(false)}>Cancelar</button></div>
      </form>}
    </Card>}</>
}
