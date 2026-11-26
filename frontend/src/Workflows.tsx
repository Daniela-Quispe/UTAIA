import { useState, type FormEvent } from 'react'
import { useSearchParams, Link } from 'react-router-dom'
import { useQueryClient } from '@tanstack/react-query'
import { ArrowRight, Bell, Check, ClipboardList, Download, FileText, RefreshCw, Settings2, Sparkles } from 'lucide-react'
import { date, num, params, useApi, write } from './api'
import { CoursePicker, coursePath, useCourse } from './App'
import { Chart, profileLink } from './Academic'
import { PedagogicalCard, StudyWorkspace } from './StudyPlans'
import { Avatar, Busy, Card, Dialog, Empty, ErrorBox, Feedback, Heading, Loading, Pager, Source, statusTone, Table, Tag } from './ui'
import type { Alert, Course, Notice, Page, Recommendation, Report, ReportDetail, Rule, Student, StudySummary } from './types'

function alertValue(value:number,unit?:string){
  if(unit==='puntos / 10')return num(value,2)+' / 10'
  if(unit==='%')return num(value,Number.isInteger(value)?0:1)+' %'
  return num(value,Number.isInteger(value)?0:1)+(unit?' '+unit:'')
}

export function Alerts() {
  const selection=useCourse(), c=selection.course, prefix=c?'/cursos/'+c.id+'/alertas':undefined
  const [search]=useSearchParams(), studentId=Number(search.get('estudiante'))||undefined
  const [status,setStatus]=useState('Vigente'),[kind,setKind]=useState(''),[page,setPage]=useState(1)
  const [detail,setDetail]=useState<Alert|null>(null),[settings,setSettings]=useState(search.get('reglas')==='true'),[message,setMessage]=useState(''),[error,setError]=useState<unknown>(),[busy,setBusy]=useState(false)
  const res=useApi<Page<Alert>&{data:Notice}>(prefix?prefix+params({state:status,kind,page,size:12,studentId}):undefined)
  const rules=useApi<Rule[]>(prefix?prefix+'/reglas':undefined)
  const cache=useQueryClient()
  async function update(path:string,method:string,body?:unknown) {
    setError(undefined);setMessage('');setBusy(true)
    try {
      const response=await write<{message?:string}>(path,method,body)
      setMessage(response?.message||'Cambios guardados.')
      setDetail(null);setSettings(false);await cache.invalidateQueries({queryKey:['api']})
    } catch(e){setError(e)} finally{setBusy(false)}
  }
  return <><Heading title="Alertas académicas" description="Revisa señales verificables y decide cómo darles seguimiento." actions={<CoursePicker value={{...selection,select(id){setPage(1);selection.select(id)}}}/>}/>
    <div className="filters"><select aria-label="Estado de la alerta" value={status} onChange={e=>{setStatus(e.target.value);setPage(1)}}><option value="">Todos los estados</option>
      {['Vigente','Revisada','Descartada','Resuelta'].map(x=><option key={x}>{x}</option>)}</select>
      <select aria-label="Regla" value={kind} onChange={e=>{setKind(e.target.value);setPage(1)}}><option value="">Todas las reglas</option>{rules.data?.map(r=><option key={r.kind} value={r.kind}>{r.name}</option>)}</select>
      <button className="button secondary" disabled={!prefix||busy} onClick={()=>setSettings(true)}><Settings2 size={16}/>Configurar reglas</button>
      <button className="button secondary" disabled={!prefix||busy} onClick={()=>update(prefix+'/evaluar','POST')}><RefreshCw size={15}/>Evaluar reglas</button></div>
    {error!==undefined&&<ErrorBox error={error}/>}
    {message&&<Feedback>{message}</Feedback>}
    {!c&&!selection.list.isPending?<Card><Empty title="Aún no hay cursos"/></Card>:res.isPending?<Loading/>:res.isError?<ErrorBox error={res.error}/>:<Card title="Señales del curso" description={res.data.total+' alertas con estos filtros'}>
      {res.data.items.length?<Table head={['Estudiante','Curso y parcial','Regla y evidencia','Indicador detectado','Umbral','Prioridad','Estado','Detección','']}>{res.data.items.map(a=><tr key={a.id}>
        <td><span className="person-cell"><Avatar name={a.student||'Estudiante'} src={a.hasPhoto?`/api/cursos/${c!.id}/estudiantes/${a.studentId}/foto`:undefined}/><Link to={profileLink(c!.id,a.studentId)}>{a.student||'Estudiante'}</Link></span></td>
        <td>{c?.name}{a.part&&<small>{a.part===1?'Primer parcial':'Segundo parcial'}</small>}</td>
        <td><strong>{a.rule}</strong><small>{a.activity}</small></td>
        <td><strong>{alertValue(a.observed,a.unit)}</strong><small>{a.indicator}</small></td>
        <td>{alertValue(a.threshold,a.unit)}</td><td><Tag tone={a.priority==='Alta'?'red':a.priority==='Moderada'?'gold':'gray'}>{a.priority??'Informativa'}</Tag></td>
        <td><Tag tone={statusTone(a.state)}>{a.state}</Tag></td><td>{date(a.date,true)}</td>
        <td><button className="button subtle" onClick={()=>setDetail(a)}>Ver evidencia <ArrowRight size={14}/></button></td></tr>)}</Table>:<Empty title="Sin alertas para esta selección"/>}
      <Pager page={page} size={res.data.size} total={res.data.total} set={setPage}/><Source data={res.data.data}/>
    </Card>}
    {settings&&<Dialog title="Reglas del curso" close={()=>setSettings(false)}>{rules.isPending?<Loading/>:rules.isError?<ErrorBox error={rules.error}/>:<form className="form" onSubmit={e=>{
      e.preventDefault();if(!prefix||!rules.data)return;const f=new FormData(e.currentTarget)
      void update(prefix+'/reglas','PUT',rules.data.map(r=>({kind:r.kind,threshold:Number(f.get(r.kind)),active:f.get(r.kind+'-enabled')==='on'})))
    }}>
      {rules.data?.map(r=><div className="rule-edit" key={r.kind}><label className="tick"><input type="checkbox" defaultChecked={r.active} name={r.kind+'-enabled'}/>{r.name}</label>
        <label>{r.unit}<input aria-label={'Umbral '+r.name} name={r.kind} type="number" min=".1" step=".1" max={r.max} defaultValue={r.threshold} required/></label></div>)}
      {error!==undefined&&<ErrorBox error={error}/>}<button className="button primary" disabled={busy}>{busy?<Busy>Guardando reglas</Busy>:'Guardar reglas'}</button></form>}</Dialog>}
    {detail&&<Dialog title={detail.rule} close={()=>setDetail(null)}>
      <p>{detail.student} · {detail.activity}</p><div className="evidence-summary"><span>{detail.indicator}</span><strong>{alertValue(detail.observed,detail.unit)}</strong><span>Umbral {alertValue(detail.threshold,detail.unit)}</span></div>
      <Table head={['Actividad','Evidencia','Dato','Fecha']}>{detail.evidence.map((e,i)=><tr key={i}><td>{e.activity}</td><td>{e.indicator}</td>
        <td>{e.indicator.startsWith('Nota')||e.indicator.startsWith('Evaluación')?alertValue(e.value,'puntos / 10'):
          e.indicator==='Estados disponibles'?alertValue(e.value,'actividades'):'—'}</td><td>{date(e.date)}</td></tr>)}</Table>
      {res.data?.data&&<Source data={res.data.data}/>}
      {error!==undefined&&<ErrorBox error={error}/>}
      <div className="dialog-actions"><button className="button secondary" disabled={busy} onClick={()=>update('/alertas/'+detail.id+'/estado','PATCH',{state:'Descartada'})}>Descartar</button>
        <button className="button primary" disabled={busy} onClick={()=>update('/alertas/'+detail.id+'/estado','PATCH',{state:'Revisada'})}><Check size={16}/>Marcar revisada</button></div>
    </Dialog>}
  </>
}
export function Recommendations() {
  const selection=useCourse(), c=selection.course,[search,setSearch]=useSearchParams()
  const sid=Number(search.get('estudiante'))||undefined, plan=search.get('plan')||undefined
  const individual=search.get('modalidad')==='individual'||!!sid||!!plan
  return <><Heading title="Recomendaciones" description="Prepara intervenciones por curso y planes individuales con revisión docente." actions={<CoursePicker value={{...selection,select(id){
    setSearch(current=>{const next=new URLSearchParams(current);next.set('curso',String(id));next.delete('estudiante');next.delete('plan');if(individual)next.set('modalidad','individual');return next})
  }}}/>}/>
    <div className="study-modalities" role="group" aria-label="Modalidad de recomendaciones">
      <button type="button" className="button secondary" aria-pressed={!individual} onClick={()=>setSearch(current=>{
        const next=new URLSearchParams(current);next.delete('modalidad');next.delete('estudiante');next.delete('plan');return next
      })}>Por curso</button>
      <button type="button" className="button secondary" aria-pressed={individual} onClick={()=>setSearch(current=>{
        const next=new URLSearchParams(current);next.set('modalidad','individual');return next
      })}>Por estudiante</button>
    </div>
    {individual?<><StudyWorkspace key={c?.id} course={c} student={sid} plan={plan}
      selectStudent={id=>setSearch(current=>{const next=new URLSearchParams(current);next.set('estudiante',String(id));next.delete('plan');return next})}
      selectPlan={id=>setSearch(current=>{const next=new URLSearchParams(current);if(id)next.set('plan',id);else next.delete('plan');return next})}/>
      {sid&&<details className="study-detail"><summary>Recomendaciones anteriores del estudiante</summary><LegacyRecommendations key={c?.id+':'+String(sid)} course={c} studentId={sid}/></details>}
    </>:<LegacyRecommendations key={c?.id} course={c}/>}
  </>
}
function LegacyRecommendations({course:c,studentId:sid}: {course?:Course;studentId?:number}) {
  const prefix=c?'/cursos/'+c.id+'/recomendaciones':undefined
  const [state,setState]=useState(''),[page,setPage]=useState(1),[selected,setSelected]=useState<Recommendation|null>(null)
  const [error,setError]=useState<unknown>(),[message,setMessage]=useState(''),[busy,setBusy]=useState(false)
  const result=useApi<Page<Recommendation>&{data:Notice}>(prefix?prefix+params({page,size:10,state,studentId:sid}):undefined)
  const assistant=useApi<{available:boolean}>('/agente/estado')
  const [assisted,setAssisted]=useState(false)
  async function update(path:string, method:string, body:unknown) {
    setBusy(true);setError(undefined);setMessage('')
    try {
      const response=await write<{message?:string}>(path,method,body)
      setMessage(response?.message||'Revisión guardada.');setSelected(null);await result.refetch()
    } catch(e){setError(e)} finally{setBusy(false)}
  }
  return <>
    <div className="filters"><select aria-label="Estado" value={state} onChange={e=>{setState(e.target.value);setPage(1)}}><option value="">Todos los estados</option>
      {['Propuesta','Aceptada','Ajustada','Descartada'].map(x=><option key={x}>{x}</option>)}</select>
      {!sid&&<button className="button primary" disabled={!prefix||busy} onClick={()=>update(prefix+'/generar?pedagogica=true','POST',{})}>
        {busy?<Busy>Generando intervenciones</Busy>:<><Sparkles size={16}/>Generar recomendaciones grupales</>}</button>}
      {sid&&<label className="tick"><input type="checkbox" disabled={!assistant.data?.available} checked={assisted} onChange={e=>setAssisted(e.target.checked)}/>Con apoyo de IA</label>}
      <button className="button secondary" disabled={!prefix||busy} onClick={()=>update(prefix+'/generar'+params({asistida:assisted}),'POST',{studentId:sid})}>
        {sid?'Generar propuestas':'Generar propuestas por indicadores'}</button></div>
    {message&&<Feedback>{message}</Feedback>}{error!==undefined&&<ErrorBox error={error}/>}
    {!c?<Card><Empty title="Aún no hay cursos"/></Card>:result.isPending?<Loading/>:result.isError?<ErrorBox error={result.error}/>:<>
      {!result.data.items.length?<Card><Empty title="Aún no hay propuestas" message="Genera propuestas a partir de los indicadores y alertas disponibles."/></Card>:<div className="recommendations-list">
        {result.data.items.map(r=><Card key={r.id}><div className="recommend-heading"><span className="metric-icon gold"><Sparkles size={19}/></span><div><h2>{r.activity}</h2><small>{r.origin} · {date(r.date)}</small></div><Tag tone={statusTone(r.state)}>{r.state}</Tag></div>
          {r.evidence.pedagogy?.intervention?<><PedagogicalCard item={{...r.evidence.pedagogy,
            intervention:{...r.evidence.pedagogy.intervention,strategy:r.action}}} evidence={r.evidence.references??[]}/>
            {r.evidence.limitation&&<small>{r.evidence.limitation}</small>}</>:<>
            <p>{r.action}</p><div className="rec-evidence"><ClipboardList size={17}/><span>{r.evidence.indicator} <strong>{num(r.evidence.value)} {r.evidence.unit}</strong> · {date(r.evidence.date)}</span></div>
            <p className="muted">Objetivo: {r.objective}</p></>}
          <div className="card-bottom">{r.studentId&&<Link to={profileLink(c!.id,r.studentId)}>Perfil del estudiante</Link>}
            <button className="button secondary" onClick={()=>setSelected(r)}>Revisar propuesta <ArrowRight size={14}/></button></div></Card>)}
      </div>}
      <Pager page={page} size={result.data.size} total={result.data.total} set={setPage}/><Source data={result.data.data}/>
    </>}
    {selected&&<Dialog title="Revisar propuesta" close={()=>setSelected(null)}><form className="form" onSubmit={e=>{
      e.preventDefault();const f=new FormData(e.currentTarget)
      void update('/recomendaciones/'+selected.id+'/estado','PATCH',{state:f.get('state'),action:f.get('action'),observations:f.get('observations')})
    }}>
      <label>Acción<textarea name="action" rows={5} defaultValue={selected.action} maxLength={1200} required/></label>
      <label>Resultado de la revisión<select name="state" defaultValue="Aceptada"><option>Aceptada</option><option>Ajustada</option><option>Descartada</option></select></label>
      <label>Observaciones<textarea name="observations" rows={3} maxLength={1200} defaultValue={selected.observations}/></label>
      <div className="evidence-summary"><span>{selected.evidence.indicator}</span><strong>{num(selected.evidence.value)} {selected.evidence.unit}</strong><span>{selected.evidence.source} · {date(selected.evidence.date)}</span></div>
      {selected.history.length>0&&<details><summary>Historial de revisión</summary><ul>{selected.history.map((h,i)=><li key={i}>{h.state} · {date(h.date,true)}{h.observations&&' · '+h.observations}</li>)}</ul></details>}
      {error!==undefined&&<ErrorBox error={error}/>}<button className="button primary" disabled={busy}>{busy?<Busy>Guardando</Busy>:'Guardar revisión'}</button>
    </form></Dialog>}
  </>
}
const reportKinds=[['curso','Informe general del curso'],['individual','Informe individual'],['primer','Primer parcial'],['segundo','Segundo parcial'],
  ['comparativo','Comparación de ambos parciales'],['calificaciones','Calificaciones'],['progreso','Actividades y progreso'],['alertas','Alertas académicas'],
  ['recomendaciones','Recomendaciones pedagógicas'],['integral','Informe académico integral'],['plan-estudio','Plan de estudio personalizado']] as const
const reportSections=[['calificaciones','Calificaciones'],['estadisticas','Estadísticas'],['progreso','Actividades y progreso'],
  ['alertas','Alertas'],['seguimiento','Seguimiento individual'],['recomendaciones','Recomendaciones']] as const
export function Reports() {
  const selection=useCourse(),c=selection.course,[search]=useSearchParams(),init=search.get('estudiante')||''
  const [student,setStudent]=useState(init),[page,setPage]=useState(1),[selected,setSelected]=useState<string>(),[error,setError]=useState<unknown>(),[busy,setBusy]=useState(false)
  const [kind,setKind]=useState<string>(init?'individual':'curso'),[part,setPart]=useState(''),[charts,setCharts]=useState(true),[ai,setAi]=useState(false)
  const [photo,setPhoto]=useState(false)
  const [custom,setCustom]=useState(false),[sections,setSections]=useState<string[]>(reportSections.map(([code])=>code))
  const [studentPage,setStudentPage]=useState(1),[studentName,setStudentName]=useState(''),[filter,setFilter]=useState('')
  const prefix=c?'/cursos/'+c.id:undefined
  const study=kind==='plan-estudio'
  const plans=useApi<Page<StudySummary>>(prefix&&study?prefix+'/planes'+params({page,size:12,studentId:student,kind:'plan'}):undefined)
  const reports=useApi<Page<Report>>(prefix?prefix+'/informes'+params({page,size:12,studentId:filter}):undefined)
  const people=useApi<Page<Student>>(prefix?prefix+'/estudiantes'+params({page:studentPage,size:50}):undefined)
  const preview=useApi<ReportDetail>(selected?'/informes/'+selected:undefined)
  async function create(event:FormEvent){
    event.preventDefault()
    if(!prefix||study)return
    setBusy(true);setError(undefined)
    try{const r=await write<Report>(prefix+'/informes','POST',{type:kind,studentId:student?Number(student):null,part:part?Number(part):null,
      sections:custom?sections:null,charts,includeAi:ai,includePhoto:!!student&&photo});await reports.refetch();setSelected(r.id)}
    catch(e){setError(e)}finally{setBusy(false)}
  }
  const edition=preview.data?.payload.edition
  return <><Heading title="Informes" description="Prepara informes académicos con datos de la última sincronización." actions={<CoursePicker value={{...selection,select(id){setStudent('');setStudentName('');setFilter('');setStudentPage(1);setPage(1);setSelected(undefined);selection.select(id)}}}/>}/>
    <Card title="Configurar informe"><form className="report-config" onSubmit={create}>
      <div className="report-fields">
        <label>Tipo de informe<select aria-label="Tipo de informe" value={kind} onChange={e=>{setKind(e.target.value);setPage(1)}}>{reportKinds.map(([code,label])=><option value={code} key={code}>{label}</option>)}</select></label>
        <label>Estudiante<select aria-label="Estudiante" value={student} required={kind==='individual'} onChange={e=>{setStudent(e.target.value);setStudentName(e.currentTarget.selectedOptions[0]?.textContent??'')}}>
          <option value="">Todo el curso</option>{student&&!people.data?.items.some(s=>String(s.id)===student)&&<option value={student}>{studentName||'Estudiante preseleccionado'}</option>}
          {people.data?.items.map(s=><option key={s.id} value={s.id}>{s.name}</option>)}</select></label>
        {!study&&<label>Parcial<select aria-label="Parcial" value={kind==='primer'?'1':kind==='segundo'?'2':kind==='comparativo'?'':part} disabled={['primer','segundo','comparativo'].includes(kind)} onChange={e=>setPart(e.target.value)}>
          <option value="">Ambos parciales</option><option value="1">Primer parcial</option><option value="2">Segundo parcial</option></select></label>}
      </div>
      {!!people.data&&people.data.total>50&&<Pager page={studentPage} size={50} total={people.data.total} set={setStudentPage}/>}
      {study?<p>Selecciona una versión guardada para descargarla con su estado de revisión.</p>:<><fieldset className="report-options"><legend>Contenido</legend>
        <label><input type="checkbox" checked={charts} onChange={e=>setCharts(e.target.checked)}/> Incluir gráficos</label>
        <label><input type="checkbox" checked={ai} onChange={e=>setAi(e.target.checked)}/> Solicitar recomendaciones con IA</label>
        {student&&<label><input type="checkbox" checked={photo} onChange={e=>setPhoto(e.target.checked)}/> Incluir fotografía autorizada</label>}
        <label><input type="checkbox" checked={custom} onChange={e=>setCustom(e.target.checked)}/> Elegir secciones</label>
        {custom&&<div className="report-sections">{reportSections.map(([code,label])=><label key={code}><input type="checkbox" checked={sections.includes(code)}
          onChange={e=>setSections(e.target.checked?[...sections,code]:sections.filter(a=>a!==code))}/> {label}</label>)}</div>}
      </fieldset>
      <button className="button primary" disabled={!prefix||busy} type="submit">{busy?<Busy>{ai?'Preparando evidencias y recomendaciones':'Generando informe'}</Busy>:<><FileText size={17}/>Generar informe</>}</button></>}
    </form></Card>
    {error!==undefined&&<ErrorBox error={error}/>}
    {study?<Card title="Planes de estudio exportables">{!c?<Empty title="Selecciona un curso"/>:plans.isPending?<Loading/>:plans.isError?<ErrorBox error={plans.error}/>:
      plans.data.items.length?<><Table head={['Estudiante','Versión','Estado','Vista previa','Archivo']}>{plans.data.items.map(p=><tr key={p.id}>
        <td>{p.student}</td><td>{p.version}</td><td>{p.state}</td>
        <td><Link to={coursePath('recomendaciones',p.courseId,p.studentId)+'&plan='+p.id}>Abrir plan</Link></td>
        <td><a className="button secondary" href={'/api/planes/'+p.id+'/pdf'}><Download size={15}/>PDF</a></td>
      </tr>)}</Table><Pager page={page} size={plans.data.size} total={plans.data.total} set={setPage}/></>:
      <Empty title="Aún no hay planes" message="Genera una propuesta desde Recomendaciones o UTAIA Assistant."/>}</Card>:
    !c&&!selection.list.isPending?<Card><Empty title="Aún no hay cursos"/></Card>:reports.isPending?<Loading/>:reports.isError?<ErrorBox error={reports.error}/>:<Card title="Informes generados">
      {(student||filter)&&<button className="button subtle" onClick={()=>{setFilter(filter?'':student);setPage(1)}}>{filter?'Ver historial completo':'Filtrar historial por estudiante'}</button>}
      {!reports.data.items.length?<Empty title="Aún no hay informes" message="Genera un PDF para el curso o un estudiante."/>:
        <Table head={['Informe','Generado','Vista previa','Archivo']}>{reports.data.items.map(r=><tr key={r.id}><td><strong>{r.title}</strong></td><td>{date(r.date,true)}</td>
          <td><button className="button subtle" onClick={()=>setSelected(r.id)}>Abrir informe</button></td><td><a className="button secondary" href={'/api/informes/'+r.id+'/descarga'}><Download size={15}/>PDF</a></td></tr>)}</Table>}
      <Pager page={page} size={reports.data.size} total={reports.data.total} set={setPage}/></Card>}
    {selected&&<Dialog title={preview.data?.title||'Informe académico'} close={()=>setSelected(undefined)}>{preview.isPending?<Loading/>:preview.isError?<ErrorBox error={preview.error}/>:preview.data&&<>
      <div className="preview-top"><div><strong>{preview.data.payload.course}</strong><span>{preview.data.payload.period}</span></div><a className="button primary" href={'/api/informes/'+selected+'/descarga'}><Download size={15}/>Descargar PDF</a></div>
      <Source data={preview.data.payload.data}/>{edition?<>
        <Table head={['Indicador','Resultado','Cobertura']}>{edition.indicators.map(i=><tr key={i.label}><td>{i.label}</td><td><strong>{i.value}</strong></td><td>{i.coverage}</td></tr>)}</Table>
        {edition.sections.map((section,i)=><details key={i} className="report-block" open={section.code==='resumen'}><summary>{section.title}</summary>
          {section.notes.map((line,j)=><p key={j}>{line}</p>)}
          {section.table&&section.table.rows.length>0&&<Table head={section.table.headers}>{section.table.rows.map((row,j)=><tr key={j}>{row.map((cell,k)=><td key={k}>{cell}</td>)}</tr>)}</Table>}
          {edition.charts&&section.graph&&<div className="report-preview-chart" aria-label={section.title}>{section.graph.values.map((value,j)=><div key={j}>
            <span>{value.label} · {num(value.value)} {section.graph?.unit}</span><progress value={value.value} max={section.graph?.maximum}/></div>)}</div>}
        </details>)}
      </>:<><div className="report-metrics"><span>Promedio {num(preview.data.payload.metrics.average)} / 10</span><span>{preview.data.payload.metrics.graded} estudiantes con notas</span></div>
      <Chart data={preview.data.payload.trend} id="report"/>
      {(['findings','alerts','recommendations'] as const).map((k,i)=><section key={k} className="report-block"><h3>{['Hallazgos','Alertas','Recomendaciones'][i]}</h3>
        {preview.data.payload[k].length?<ul>{preview.data.payload[k].map((x,n)=><li key={n}>{x}</li>)}</ul>:<p>Sin elementos registrados.</p>}</section>)}</>}
    </>}</Dialog>}
  </>
}
