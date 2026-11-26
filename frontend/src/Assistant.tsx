import { useEffect, useId, useRef, useState } from 'react'
import { Link, useSearchParams } from 'react-router-dom'
import { Activity, ArrowUp, Bell, BookOpen, ChartNoAxesCombined, Clipboard, Download, FileText, History, Pencil, Plus, Search, Sparkles, Square, Trash2, Users } from 'lucide-react'
import { Bar, BarChart, CartesianGrid, Line, LineChart, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts'
import { date, num, params, streamAnswer, useApi, write } from './api'
import { CoursePicker, coursePath, useCourse, useUser } from './App'
import { PedagogicalCard } from './StudyPlans'
import { Avatar, Busy, Dialog, Empty, ErrorBox, Feedback, Heading, Loading, Table, Tag } from './ui'
import type { AgentHealth, Answer, Cell, Chat, Evidence, Message, Page, Student } from './types'

const suggestions=[
  {icon:ChartNoAxesCombined,title:'Rendimiento del curso',question:'¿Cuál es el promedio del curso y cómo ha evolucionado?'},
  {icon:Bell,title:'Señales para dar seguimiento',question:'¿Qué estudiantes tienen alertas vigentes y qué evidencia las sustenta?'},
  {icon:Activity,title:'Actividades por reforzar',question:'¿Qué actividades tienen resultados más bajos? Muéstrame los datos.'},
  {icon:Users,title:'Entregas y progreso',question:'¿Cuáles son las actividades con entregas pendientes y qué cobertura tenemos?'},
]
const prettyTool=(name:string)=>name.replaceAll('_',' ')
function cell(value?:Cell) {
  if(value==null)return 'Sin dato'
  if(typeof value==='boolean')return value?'Sí':'No'
  return typeof value==='number'?num(value,Number.isInteger(value)?0:2):String(value)
}
const evidenceText=(value:Evidence['value'])=>typeof value==='object'&&value!==null
  ?Object.entries(value).map(([k,v])=>k+': '+cell(v)).join(' · '):cell(value)
function exportAnswer(question:string, answer:Answer) {
  const text=['UTAIA Assistant',question,answer.answer,'','Hechos verificados',...answer.facts.map(f=>f.label+': '+evidenceText(f.value)),
    '','Inferencias',...answer.inferences.map(x=>x.text),'','Propuestas pedagógicas',...answer.recommendations.map(x=>x.text),'',
    answer.uncertainty||'',...answer.sources.map(x=>x.source+' · '+date(x.updated,true)),
    ...answer.tables.flatMap(t=>['',t.title,...t.rows.map(row=>Object.entries(row).map(([name,value])=>name+' '+cell(value)).join(' · '))])].join('\n')
  const url=URL.createObjectURL(new Blob([text],{type:'text/plain;charset=utf-8'}))
  const link=document.createElement('a');link.href=url;link.download='UTAIA-analisis.txt';link.click();setTimeout(()=>URL.revokeObjectURL(url),1500)
}
function AnswerCard({question,value,exchangeId}: {question:string;value:Answer;exchangeId:string}) {
  const [copied,setCopied]=useState(false)
  const [sourcesOpen,setSourcesOpen]=useState(false)
  const [pdf,setPdf]=useState<string>()
  const [reporting,setReporting]=useState(false)
  const [reportError,setReportError]=useState<unknown>()
  const prefix=useId()
  function openEvidence(id:string) {
    setSourcesOpen(true)
    requestAnimationFrame(()=>{
      const item=document.getElementById(prefix+id)
      item?.scrollIntoView({block:'center'})
      item?.focus({preventScroll:true})
    })
  }
  async function generateReport(){
    if(reporting)return
    setReporting(true);setReportError(undefined)
    try{
      const created=await write<{id:string}>(`/cursos/${value.courseId}/informes`,'POST',{type:'asistente',exchangeId})
      setPdf(`/api/informes/${created.id}/descarga`)
    }catch(error){setReportError(error)}finally{setReporting(false)}
  }
  const sections=[
    {title:'Inferencias',items:value.inferences},
    {title:'Propuestas pedagógicas',items:value.recommendations},
  ]
  return <div className="answer-body"><div className="answer-heading"><span className="assistant-token"><Sparkles size={19}/></span><strong>UTAIA Assistant</strong><Tag tone="gold">{value.model}</Tag></div>
    <p className="answer-main">{value.answer}</p>
    {value.facts.length>0&&<section className="answer-block"><h3>Hechos verificados</h3><ul>{value.facts.map(f=><li key={f.id}><strong>{f.label}</strong> <span>{evidenceText(f.value)}</span></li>)}</ul></section>}
    {sections.map(({title,items})=>items.length>0&&
      <section key={title} className="answer-block"><h3>{title}</h3><ul>{items.map((item,i)=><li key={i}>{item.text}
        <span className="evidence-links">{item.evidence.map(id=><button key={id} type="button" onClick={()=>openEvidence(id)} aria-label={'Consultar evidencia '+id}>{id}</button>)}</span>
      </li>)}</ul></section>)}
    {value.uncertainty&&<Feedback>{value.uncertainty}</Feedback>}
    {value.studyGroup?.map(group=><section className="answer-block" key={group.text.diagnosis}><h3>Intervenciones del curso</h3>
      {group.text.recommendations.map((r,index)=><PedagogicalCard key={r.activity} item={r} evidence={group.evidence} expanded={index===0}/>)}
    </section>)}
    {value.charts.map((chart,i)=><AnswerChart key={i} chart={chart}/>)}
    {value.tables.map((t,i)=>{
      const columns=[...new Set(t.rows.flatMap(row=>Object.keys(row)))]
      return <details key={i} className="chat-details"><summary>{t.title}</summary><Table head={columns}>
        {t.rows.map((row,j)=><tr key={j}>{columns.map(k=><td key={k}>{cell(row[k])}</td>)}</tr>)}</Table></details>
    })}
    {!!value.savedPlans?.length&&<div className="chat-actions">{value.savedPlans.map(plan=>
      <Link key={plan.id} className="button secondary" to={coursePath('recomendaciones',value.courseId,plan.studentId)+'&plan='+plan.id}>
        <Sparkles size={15}/>{plan.kind==='plan'?'Revisar plan':'Revisar refuerzo'} · {plan.student} · v{plan.version}
      </Link>)}</div>}
    <div className="chat-actions">
      {value.academic?.intent==='notifications'&&<Link className="button secondary" to={coursePath('notificaciones',value.courseId)}>
        <Bell size={15}/>Ver Notificaciones</Link>}
      <Link className="button subtle" to={coursePath('inicio',value.courseId)}><BookOpen size={15}/>Ver curso</Link>
      {value.studentId&&<Link className="button subtle" to={'/cursos/'+value.courseId+'/estudiantes/'+value.studentId}><Users size={15}/>Ver perfil</Link>}
      <Link className="button subtle" to={coursePath('alertas',value.courseId,value.studentId)}><Bell size={15}/>Ver alertas</Link>
      {value.evidence.length>0&&(pdf?<a className="button secondary" href={pdf}><Download size={15}/>Descargar informe PDF</a>:
        <button className="button secondary" disabled={reporting} onClick={()=>void generateReport()}><FileText size={15}/>{reporting?'Generando PDF…':'Generar informe PDF'}</button>)}
      <Link className="button subtle" to={coursePath('informes',value.courseId,value.studentId)}><FileText size={15}/>Preparar informe</Link>
      <Link className="button subtle" to={coursePath('recomendaciones',value.courseId,value.studentId)}><Sparkles size={15}/>Propuestas</Link>
    </div>
    {reportError!==undefined&&<ErrorBox error={reportError}/>}
    {(value.sources.length>0||value.tools.length>0)&&<details className="chat-details" open={sourcesOpen} onToggle={event=>setSourcesOpen(event.currentTarget.open)}><summary>Fuentes y herramientas</summary>
      {value.sources.map((source,i)=><p key={i}>{source.source} · {date(source.updated,true)}{source.partial&&' · Datos incompletos'}</p>)}
      {value.tools.map((t,i)=><div className="tool-row" key={i}><span>{prettyTool(t.name)}</span><Tag tone={t.ok?'green':'red'}>{t.ok?t.evidenceCount+' evidencias':'Sin resultado'}</Tag></div>)}
      {value.evidence.length>0&&<ul>{value.evidence.map(f=><li key={f.id} id={prefix+f.id} tabIndex={-1}><strong>{f.id}</strong> {f.label} · {evidenceText(f.value)}
        {f.url&&<a className="card-link" href={f.url} target="_blank" rel="noreferrer">Abrir actividad en Moodle</a>}</li>)}</ul>}
    </details>}
    <div className="chart-footer"><button className="button subtle" onClick={async()=>{try{await navigator.clipboard.writeText([value.answer,...value.facts.map(f=>f.label+': '+evidenceText(f.value))].join('\n'));setCopied(true)}catch{setCopied(false)}}}>
      <Clipboard size={15}/>{copied?'Copiado':'Copiar'}</button><button className="button subtle" onClick={()=>exportAnswer(question,value)}><Download size={15}/>Exportar análisis</button></div>
  </div>
}
function AnswerChart({chart}: {chart:Answer['charts'][number]}) {
  const legend=chart.legend??(chart.unit==='estudiantes'?'Estudiantes':'Promedio')
  const maximum=chart.maximum??(chart.unit==='/ 10'?10:'auto')
  const horizontal=chart.kind!=='line'&&chart.series.some(p=>p.label.length>17)
  const grouped=chart.kind==='grouped'
  const height=horizontal?Math.min(540,Math.max(170,chart.series.length*(grouped?44:34))):205
  const formatLabel=(label:string)=>label.length>24?label.slice(0,23)+'…':label
  return <section className="chat-chart"><h3>{chart.title}</h3><p className="muted">{legend}{grouped?' y segundo parcial':''} · {chart.unit}{typeof maximum==='number'?' · escala de 0 a '+maximum:''}</p>
    <ResponsiveContainer width="100%" height={height}>
      {chart.kind==='line'?<LineChart data={chart.series}><CartesianGrid strokeDasharray="4 4"/><XAxis dataKey="label" tickFormatter={formatLabel}/><YAxis domain={[0,maximum]}/>
        <Tooltip/><Line dataKey="value" name={legend} stroke="#ac2626" strokeWidth={2.5} isAnimationActive={false}/></LineChart>:
      <BarChart data={chart.series} layout={horizontal?'vertical':'horizontal'} margin={{left:0,right:15,top:10,bottom:5}}>
        <CartesianGrid strokeDasharray="4 4"/>
        {horizontal?<XAxis type="number" domain={[0,maximum]}/>:<XAxis dataKey="label" tickFormatter={formatLabel}/>}
        {horizontal?<YAxis type="category" width={140} dataKey="label" tickFormatter={formatLabel}/>:<YAxis domain={[0,maximum]}/>}
        <Tooltip/><Bar dataKey="value" name={legend} fill="#ac2626" radius={[4,4,0,0]} isAnimationActive={false}/>
        {grouped&&<Bar dataKey="comparison" name="Segundo parcial" fill="#b48309" radius={[4,4,0,0]} isAnimationActive={false}/>}
      </BarChart>}</ResponsiveContainer>
    <details className="chat-details"><summary>Valores del gráfico</summary><Table head={grouped?['Categoría',legend,'Segundo parcial']:['Categoría',legend]}>
      {chart.series.map((point,index)=><tr key={index}><td>{point.label}</td><td>{cell(point.value)}</td>{grouped&&<td>{cell(point.comparison)}</td>}</tr>)}
    </Table></details></section>
}
export function Assistant() {
  const selection=useCourse(), active=selection.course, user=useUser(), [search,setSearch]=useSearchParams()
  const [term,setTerm]=useState(''),[prompt,setPrompt]=useState(''),[current,setCurrent]=useState<string|null>(null)
  const [student,setStudent]=useState(search.get('estudiante')||''),[writing,setWriting]=useState(false)
  const [error,setError]=useState<unknown>(),[sent,setSent]=useState(''),[dialog,setDialog]=useState<'rename'|'remove'|null>(null),[historyOpen,setHistoryOpen]=useState(false)
  const [phase,setPhase]=useState(''),[partial,setPartial]=useState('')
  const control=useRef<AbortController|null>(null), requestId=useRef<string|null>(null), end=useRef<HTMLDivElement>(null)
  const chats=useApi<Chat[]>('/agente/conversaciones'+params({q:term})),health=useApi<AgentHealth>('/agente/estado',13000)
  const history=useApi<{conversation:Chat;messages:Message[]}>(current?'/agente/conversaciones/'+current:undefined)
  const people=useApi<Page<Student>>(active?'/cursos/'+active.id+'/estudiantes?size=100':undefined)
  const selected=people.data?.items.find(p=>p.id===Number(student))
  const messages=history.data?.messages??[]
  useEffect(()=>{if(writing||messages.length>0)end.current?.scrollIntoView({block:'nearest'})},[writing,messages.length])
  useEffect(()=>()=>control.current?.abort(),[])
  function cancel() {
    const pending=control.current,id=requestId.current
    if(!pending||!id)return
    control.current=null
    requestId.current=null
    void write(`/agente/consultas/${id}/cancelar`,'POST').catch(()=>undefined)
    pending.abort()
    setPrompt(sent);setWriting(false);setSent('');setPhase('');setPartial('')
  }
  function reset() {cancel();control.current=null;requestId.current=null;setWriting(false);setCurrent(null);setError(undefined);setSent('');setPrompt('');setDialog(null);setPhase('');setPartial('')}
  function useChat(c:Chat) {
    reset();setStudent(c.studentId?String(c.studentId):'')
    setSearch(p=>{const a=new URLSearchParams(p);a.set('curso',String(c.courseId));if(c.studentId)a.set('estudiante',String(c.studentId));else a.delete('estudiante');return a})
    setCurrent(c.id);setHistoryOpen(false)
  }
  async function send(text:string) {
    text=text.trim()
    if(!text||!active||writing)return
    const abort=new AbortController(),id=crypto.randomUUID();control.current=abort;requestId.current=id
    setPrompt('');setWriting(true);setError(undefined);setSent(text);setPartial('');setPhase('Consultando el contexto académico.')
    try {
      const out=await streamAnswer<{conversationId:string;response:Answer}>({
        question:text,courseId:active.id,studentId:student?Number(student):null,conversationId:current,requestId:id
      },abort.signal,(kind,fragment)=>{
        if(control.current!==abort)return
        if(kind==='phase')setPhase(fragment)
        else setPartial(previous=>previous+fragment)
      })
      if(control.current!==abort)return
      setCurrent(out.conversationId)
      if(current)await history.refetch()
      await chats.refetch()
    } catch(e){
      if(control.current===abort){
        if(!abort.signal.aborted)setError(e)
        setPrompt(text)
      }
    }
    finally{if(control.current===abort){setWriting(false);setSent('');setPhase('');setPartial('');control.current=null;requestId.current=null}}
  }
  async function change(title?:string) {
    if(!current)return
    try{
      if(dialog==='remove'){await write('/agente/conversaciones/'+current,'DELETE');reset()}
      else {await write('/agente/conversaciones/'+current,'PATCH',{title});setDialog(null);await history.refetch()}
      await chats.refetch()
    }catch(e){setError(e)}
  }
  return <><Heading title="UTAIA Assistant" description="Consulta datos académicos y revisa la evidencia de cada respuesta."
    actions={<><Tag tone={health.data?.available?'green':'gray'}>{health.data?.available?'Modelo local disponible':'Modelo no disponible'}</Tag><CoursePicker value={{...selection,select(id){reset();setStudent('');selection.select(id)}}}/></>}/>
    <div className="chat-layout">
    <aside className={'chat-history '+(historyOpen?'chat-history-open':'')} aria-label="Historial de conversaciones">
      <button className="button primary" onClick={()=>{reset();setHistoryOpen(false)}}><Plus size={17}/>Nueva conversación</button>
      <label className="search-field"><Search size={15}/><input placeholder="Buscar conversaciones" aria-label="Buscar conversaciones" value={term} onChange={e=>setTerm(e.target.value)}/></label>
      <h2>Conversaciones</h2>
      {chats.isPending?<Loading/>:chats.isError?<ErrorBox error={chats.error}/>:chats.data.length?chats.data.map(c=><button key={c.id} className={'chat-history-item '+(current===c.id?'active':'')} onClick={()=>useChat(c)}>
        <History size={16}/><span>{c.title}<small>{date(c.updated)}</small></span></button>):<p className="muted">Aún no tienes conversaciones guardadas.</p>}
    </aside>
    <section className="chat-main" aria-label="Conversación">
      <div className="chat-bar"><button className="button subtle chat-history-toggle" onClick={()=>setHistoryOpen(!historyOpen)}><History size={16}/>Historial</button>
        <label className="course-picker"><Users size={16}/><select aria-label="Estudiante opcional" value={student} disabled={!!current||writing} onChange={e=>setStudent(e.target.value)}>
          <option value="">Contexto del curso</option>{people.data?.items.map(p=><option value={p.id} key={p.id}>{p.name}</option>)}</select></label>
        {current&&<div className="row-actions"><button className="icon-button" aria-label="Renombrar conversación" onClick={()=>setDialog('rename')}><Pencil size={16}/></button>
          <button className="icon-button" aria-label="Eliminar conversación" onClick={()=>setDialog('remove')}><Trash2 size={16}/></button></div>}</div>
      <div className="chat-scroll" aria-live="polite">
      {!active&&!selection.list.isPending?<Empty title="Selecciona un curso" message="Los cursos asignados se habilitan para el asistente."/>:!messages.length&&!writing&&!current?
        <div className="chat-intro"><span className="chat-emblem"><Sparkles size={36} strokeWidth={1.6}/></span>
          <h2>¿Qué quieres explorar hoy?</h2><p>{selected?'Consulta el seguimiento de '+selected.name+'.':'Consulta datos de '+(active?.name||'tu curso')+' con evidencia verificable.'}</p>
          <div className="suggestions">{suggestions.map(({icon:Icon,title,question})=><button disabled={!active||writing} onClick={()=>void send(question)} key={title}>
            <span><Icon size={18}/></span><strong>{title}</strong><small>{question}</small></button>)}</div>
        </div>:<>
        {history.isFetching&&messages.length===0&&!writing&&<Loading/>}
        {history.isError&&current&&<ErrorBox error={history.error}/>}
        {messages.map(m=><article className="chat-exchange" key={m.id}><div className="chat-user"><div>{m.question}</div><Avatar name={user.name}/></div>
          <AnswerCard question={m.question} value={m.response} exchangeId={m.id}/></article>)}
        {writing&&<article className="chat-exchange"><div className="chat-user"><div>{sent}</div><Avatar name={user.name}/></div>
          {partial&&<div className="answer-body"><p className="answer-main">{partial}</p></div>}
          <div className="thinking" role="status"><Busy>{phase}</Busy></div></article>}
      </>}
      <div ref={end}/></div>
      <div className="composer">
        {error!==undefined&&<ErrorBox error={error}/>}
        {!health.isPending&&!health.data?.available&&<Feedback>{health.data?.message||'El modelo local no está disponible.'}</Feedback>}
        <form onSubmit={e=>{e.preventDefault();void send(prompt)}}>
          <textarea aria-label="Pregunta para UTAIA Assistant" placeholder="Pregunta sobre tu curso…" rows={2} maxLength={1000} value={prompt}
            onChange={e=>setPrompt(e.target.value)} onKeyDown={e=>{if(e.key==='Enter'&&!e.shiftKey&&!e.nativeEvent.isComposing){e.preventDefault();void send(prompt)}}}/>
          {writing?<button key="cancel" type="button" className="button primary" aria-label="Cancelar consulta" onClick={event=>{event.preventDefault();cancel()}}><Square size={17}/></button>:
            <button key="send" type="submit" className="button primary" aria-label="Enviar pregunta" disabled={!prompt.trim()||!active}><ArrowUp size={21}/></button>}
        </form><small>Enter para enviar · Mayús + Enter para una nueva línea</small>
      </div>
    </section></div>
    {dialog&&<Dialog title={dialog==='remove'?'Eliminar conversación':'Renombrar conversación'} close={()=>setDialog(null)}>
      {dialog==='remove'?<><p>Se eliminarán los mensajes de esta conversación.</p><div className="dialog-actions"><button className="button secondary" onClick={()=>setDialog(null)}>Cancelar</button>
        <button className="button primary" onClick={()=>change()}>Eliminar conversación</button></div></>:<form className="form" onSubmit={e=>{e.preventDefault();void change(String(new FormData(e.currentTarget).get('title')||''))}}>
        <label>Título<input name="title" required maxLength={100} defaultValue={history.data?.conversation.title}/></label><button className="button primary">Guardar título</button></form>}
    </Dialog>}
  </>
}
