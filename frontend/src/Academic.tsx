import { useState, type ReactNode } from 'react'
import { Link, useParams } from 'react-router-dom'
import { Area, AreaChart, Bar, BarChart, CartesianGrid, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts'
import { Activity as ActivityIcon, ArrowRight, Bell, BookOpen, CalendarDays, ChartNoAxesCombined, CheckCheck, ClipboardList, Download,
  ExternalLink, Grid2X2, List, Search, Sparkles, TrendingUp, Users } from 'lucide-react'
import { date, labelType, num, params, shortDate, useApi, write } from './api'
import { CoursePicker, coursePath, useCourse, useUser } from './App'
import { EvaluationSummary, MoodleSync, PartialBreakdown, gradePoint } from './Evaluation'
import { Avatar, Card, Dialog, Empty, ErrorBox, Heading, Loading, Pager, Source, statusTone, Table, Tag } from './ui'
import type { Activity, Alert, Bucket, Course, EvaluationBook, Grade, Group, Metrics, Notice, Page, Profile, Student, Trend } from './types'

export const photo = (course:number,student:Student) => student.hasPhoto?'/api/cursos/'+course+'/estudiantes/'+student.id+'/foto':undefined
export const profileLink = (course:number,student:number) => '/cursos/'+course+'/estudiantes/'+student
const querySource = (course?:Course) => course?.demo?'Datos ficticios':'Moodle'
export function Chart({data,id='trend'}: {data:Trend[];id?:string}) {
  if(!data.length) return <Empty title="Sin tendencia disponible" message="Se requieren notas con fecha para mostrar la evolución."/>
  const entries=data.map(p=>({...p,label:shortDate(p.date)}))
  return <div className="chart-wrap" aria-label="Evolución del rendimiento, escala de 0 a 10" role="img">
    <ResponsiveContainer width="100%" height={244}>
      <AreaChart data={entries} margin={{top:14,right:20,bottom:4,left:-15}}>
        <defs><linearGradient id={id} x1="0" y1="0" x2="0" y2="1"><stop offset="0%" stopColor="#be3030" stopOpacity={.20}/><stop offset="100%" stopColor="#be3030" stopOpacity={.018}/></linearGradient></defs>
        <CartesianGrid vertical={false} stroke="#ece9e9" strokeDasharray="4 4"/>
        <XAxis dataKey="label" axisLine={false} tickLine={false} tickMargin={11} tick={{fontSize:11,fill:'#6c6b73'}}/>
        <YAxis domain={[0,10]} ticks={[0,2,4,6,8,10]} axisLine={false} tickLine={false} tick={{fontSize:11,fill:'#6c6b73'}}/>
        <Tooltip labelStyle={{color:'#702222'}} formatter={(value)=>[num(Number(value))+' / 10','Promedio']} contentStyle={{borderRadius:12,borderColor:'#eee0df'}}/>
        <Area dataKey="value" type="monotone" stroke="#af2626" strokeWidth={2.8} fill={'url(#'+id+')'} dot={{fill:'#fff',stroke:'#af2626',strokeWidth:2,r:4}} activeDot={{r:6}} isAnimationActive={false}/>
      </AreaChart>
    </ResponsiveContainer>
  </div>
}
export function Distribution({data}: {data:Bucket[]}) {
  return data.length?<div className="chart-wrap" role="img" aria-label="Distribución de promedios estudiantiles sobre diez"><ResponsiveContainer width="100%" height={230}>
    <BarChart data={data} margin={{top:10,right:8,bottom:7,left:-18}} barCategoryGap="34%">
      <CartesianGrid vertical={false} stroke="#eeebeb" strokeDasharray="4 4"/><XAxis dataKey="range" tickLine={false} axisLine={false} tickMargin={9}/>
      <YAxis allowDecimals={false} tickLine={false} axisLine={false}/><Tooltip formatter={(n)=>[n,'Estudiantes']} contentStyle={{borderRadius:12}}/>
      <Bar dataKey="count" fill="#bd3636" radius={[5,5,0,0]} isAnimationActive={false}/>
    </BarChart></ResponsiveContainer></div>:<Empty title="Sin calificaciones" message="Aún no hay datos para calcular la distribución."/>
}

function Metric({title,value,unit,children,icon,tone}: {title:string;value:ReactNode;unit?:string;children?:ReactNode;icon:ReactNode;tone:string}) {
  return <div className="metric"><div className="metric-top"><span className={'metric-icon '+tone}>{icon}</span><span>{title}</span></div>
    <div className="metric-value">{value}{unit&&<small>{unit}</small>}</div><div className="metric-caption">{children}</div></div>
}
function SummaryCards({m}: {m:Metrics}) {
  return <div className="metrics-grid">
    <Metric title="Estudiantes" value={m.students} icon={<Users size={20}/>} tone="rose"><span>{m.graded} con calificación disponible</span></Metric>
    <Metric title="Promedio UTAIA" value={num(m.average)} unit={m.average==null?undefined:'/ '+m.scale} icon={<TrendingUp size={20}/>} tone="gold">{m.average==null?'Datos insuficientes':'Escala normalizada'}</Metric>
    <Metric title="Progreso académico" value={num(m.progress,0)} unit={m.progress==null?undefined:'%'} icon={<CheckCheck size={20}/>} tone="green">{m.progress==null?'No disponible':m.completed+' registros completados'}</Metric>
    <Metric title="Alertas vigentes" value={m.activeAlerts} icon={<Bell size={19}/>} tone="rose"><span className="metric-dot"/>{m.activeAlerts?'Señales para revisar':'Sin alertas activas'}</Metric>
  </div>
}
export function Dashboard() {
  const user=useUser(), selection=useCourse(), c=selection.course
  const metrics=useApi<Metrics>(c?'/cursos/'+c.id+'/indicadores':undefined)
  const alerts=useApi<Page<Alert>>(c?'/cursos/'+c.id+'/alertas?state=Vigente&size=3':undefined)
  const m=metrics.data
  return <>
    <Heading title="Vista general" description="Sigue el rendimiento y las señales académicas de tus cursos." actions={<><MoodleSync course={c} key={c?.id}/><CoursePicker value={selection}/></>}/>
    {selection.list.isPending?<Loading/>:selection.list.isError?<ErrorBox error={selection.list.error}/>:!c?<Card><Empty title="Aún no hay cursos" message="Los cursos asignados aparecerán en este espacio." /></Card>:<>
      <section className="hero" aria-label="Curso seleccionado">
        <div className="hero-text"><div className="hero-kicker"><span/><span>{querySource(c)}</span></div>
          <h2>Hola, {user.name.split(' ')[0]}</h2><p>{c.name}{c.period&&<><span className="hero-separator">·</span>{c.period}</>}</p>
          <Link className="hero-link" to={coursePath('analitica',c.id)}>Explorar curso <ArrowRight size={16}/></Link></div>
        <div className="hero-art" aria-hidden="true"><i className="hero-path one"/><i className="hero-path two"/><i className="hero-path three"/>
          <div className="hero-symbol"><ChartNoAxesCombined size={58} strokeWidth={1.4}/></div><div className="hero-star"><Sparkles size={23} strokeWidth={1.8}/></div><b/><em/></div>
      </section>
      {metrics.isPending?<Loading/>:metrics.isError?<ErrorBox error={metrics.error}/>:m&&(
        m.graded===0&&m.completionCoverage===0
          ? <Card><Empty title="Datos insuficientes" message="La fuente aún no ofrece calificaciones ni finalización para este curso."/><Source data={m.data}/></Card>
          : <>
        <SummaryCards m={m}/>
        <EvaluationSummary course={c}/>
        <div className="dashboard-grid">
          <Card title="Evolución del rendimiento" description="Promedio por evaluación · escala de 0 a 10" actions={<span className="chart-legend"><i/> Promedio</span>}>
            <Chart data={m.trend}/>{m.trend.length>0&&<div className="chart-footer"><span><CalendarDays size={14}/> {m.trend.length} evaluaciones con fecha</span><Link to={coursePath('analitica',c.id)}>Ver analítica <ArrowRight size={14}/></Link></div>}
          </Card>
          <Card title="Alertas recientes" description="Situaciones que conviene revisar" actions={<span className="round-icon rose"><Bell size={17}/></span>} className="recent-panel">
            {alerts.isPending?<Loading/>:alerts.isError?<ErrorBox error={alerts.error}/>:alerts.data?.items.length?<ul className="recent-list">
              {alerts.data.items.map(a=><li key={a.id}><Avatar name={a.student||'Estudiante'}/><div><strong>{a.student}</strong><small>{a.rule}</small></div><Link to={profileLink(c.id,a.studentId)} className="icon-button" aria-label={'Ver perfil de '+a.student}><ArrowRight size={15}/></Link></li>)}
            </ul>:<Empty title="Sin alertas vigentes" message="Las señales del curso aparecerán aquí."/>}
            <Link className="card-link" to={coursePath('alertas',c.id)}>Ver todas las alertas <ArrowRight size={15}/></Link>
          </Card>
          <Card title="Distribución de calificaciones" description={m.graded+' estudiantes con promedio calculable'}><Distribution data={m.distribution}/></Card>
          <div className="assistant-callout"><span className="assistant-callout-icon"><Sparkles size={22}/></span><h2>UTAIA Assistant</h2>
            <p>Pregunta por el progreso, las entregas o las oportunidades de refuerzo de este curso.</p>
            <Link className="button gold-button" to={coursePath('asistente',c.id)}>Abrir asistente <ArrowRight size={15}/></Link></div>
        </div>
        <Card title="Cobertura de datos" className="coverage"><div className="coverage-grid">
          <div><b>{m.evaluated} / {m.activities}</b><span>Actividades evaluadas</span></div><div><b>{m.completionCoverage} / {m.completionExpected}</b><span>Registros de finalización</span></div>
          <div><b>{m.withoutGrade}</b><span>Estudiantes sin promedio</span></div><div><b>{m.pending??'—'}</b><span>Registros pendientes</span></div>
        </div><p className="muted">{m.method}. La nota oficial de Moodle se consulta por separado.</p><Source data={m.data}/></Card>
      </>)}
    </>}
  </>
}
export function Courses() {
  const user=useUser()
  const [q,setQ]=useState(''),[period,setPeriod]=useState(''),[sort,setSort]=useState(''),[page,setPage]=useState(1),[grid,setGrid]=useState(true)
  const [editing,setEditing]=useState<Course|null>(null),[saving,setSaving]=useState(false),[problem,setProblem]=useState<unknown>()
  const res=useApi<Page<Course>&{periods:string[]}>('/cursos'+params({q,period,sort,page,size:9}))
  async function savePeriod(form:HTMLFormElement) {
    if(!editing)return
    setSaving(true);setProblem(undefined)
    try{await write('/cursos/'+editing.id+'/periodo','PATCH',{period:new FormData(form).get('period')});setEditing(null);await res.refetch()}
    catch(error){setProblem(error)}finally{setSaving(false)}
  }
  const edit=(c:Course)=><><MoodleSync course={c}/>{user.role==='Administrador'&&<button className="button subtle" onClick={()=>{setProblem(undefined);setEditing(c)}}>Editar período</button>}</>
  return <><Heading title="Mis cursos" description="Consulta los cursos a los que tienes acceso." />
    <div className="filters"><label className="search-field"><Search size={16}/><input aria-label="Buscar curso" placeholder="Buscar por nombre o código" value={q} onChange={e=>{setQ(e.target.value);setPage(1)}}/></label>
      <select aria-label="Período" value={period} onChange={e=>{setPeriod(e.target.value);setPage(1)}}><option value="">Todos los períodos</option>{res.data?.periods.map(p=><option key={p}>{p}</option>)}</select>
      <select aria-label="Orden" value={sort} onChange={e=>{setSort(e.target.value);setPage(1)}}><option value="">Más recientes</option><option value="nombre">Por nombre</option></select>
      <div className="segmented"><button className={grid?'active':''} onClick={()=>setGrid(true)} aria-label="Vista de tarjetas" aria-pressed={grid}><Grid2X2 size={17}/></button><button className={!grid?'active':''} onClick={()=>setGrid(false)} aria-label="Vista de tabla" aria-pressed={!grid}><List size={17}/></button></div></div>
    {res.isPending?<Loading/>:res.isError?<ErrorBox error={res.error}/>:!res.data.items.length?<Card><Empty title="Sin cursos para esta selección" /></Card>:<>
      {grid?<div className="cards-grid">{res.data.items.map((c,i)=><div className="course-tile" key={c.id}><div className={'course-tile-top theme-'+i%3}><span><BookOpen size={25}/></span><Tag tone={c.demo?'gold':'green'}>{querySource(c)}</Tag></div>
        <div className="course-tile-body"><small>{c.code||c.category||'Curso'}</small><h2>{c.name}</h2><p>{c.period||'Sin período informado'}</p>
        <div><span><Users size={16}/> {c.students??'—'} estudiantes</span><Link to={coursePath('inicio',c.id)}>Ver curso <ArrowRight size={15}/></Link></div>
        {c.moodleLink&&<a className="moodle-link" href={c.moodleLink} target="_blank" rel="noreferrer">Abrir Moodle <ExternalLink size={13}/></a>}{edit(c)}</div></div>)}</div>:
        <Card><Table head={['Curso','Período','Matrícula','Origen','Acciones']} >{res.data.items.map(c=><tr key={c.id}><td><strong>{c.name}</strong><small>{c.code}</small></td><td>{c.period||'Sin período informado'}</td><td>{c.students}</td><td>{querySource(c)}</td><td><Link to={coursePath('inicio',c.id)}>Ver curso</Link> {edit(c)}</td></tr>)}</Table></Card>}
      <Pager page={page} size={res.data.size} total={res.data.total} set={setPage}/></>}
    {editing&&<Dialog title="Período académico" close={()=>setEditing(null)}><form className="form" onSubmit={e=>{e.preventDefault();void savePeriod(e.currentTarget)}}>
      <label>{editing.name}<input name="period" defaultValue={editing.period} maxLength={120} placeholder="Período autorizado"/></label>
      {problem!==undefined&&<ErrorBox error={problem}/>}<button className="button primary" disabled={saving}>Guardar período</button></form></Dialog>}
  </>
}
export function Students() {
  const selection=useCourse(), c=selection.course
  const [q,setQ]=useState(''),[state,setState]=useState(''),[page,setPage]=useState(1),[grid,setGrid]=useState(false)
  const res=useApi<Page<Student>>(c?'/cursos/'+c.id+'/estudiantes'+params({q,state,page,size:12}):undefined)
  return <><Heading title="Estudiantes" description="Busca estudiantes y consulta su seguimiento individual." actions={<CoursePicker value={{...selection,select(id){setPage(1);selection.select(id)}}}/>}/>
    <div className="filters"><label className="search-field"><Search size={16}/><input placeholder="Buscar por nombre o identificador" aria-label="Buscar estudiante" value={q} onChange={e=>{setQ(e.target.value);setPage(1)}}/></label>
      <select aria-label="Estado de matrícula" value={state} onChange={e=>{setState(e.target.value);setPage(1)}}><option value="">Todas las matrículas</option><option value="activa">Activas</option><option value="inactiva">Inactivas</option></select>
      <div className="segmented"><button onClick={()=>setGrid(false)} aria-label="Vista de tabla" aria-pressed={!grid} className={!grid?'active':''}><List size={17}/></button><button onClick={()=>setGrid(true)} aria-label="Vista de tarjetas" aria-pressed={grid} className={grid?'active':''}><Grid2X2 size={17}/></button></div></div>
    {!c&&!selection.list.isPending?<Card><Empty title="Aún no hay un curso activo"/></Card>:res.isPending?<Loading/>:res.isError?<ErrorBox error={res.error}/>:!res.data.items.length?<Card><Empty/></Card>:<>
      {grid?<div className="cards-grid">{res.data.items.map(s=><Card key={s.id}><div className="student-tile"><Avatar name={s.name} src={photo(c!.id,s)} large/><h2>{s.name}</h2><span>{s.academicCode||'Identificador no disponible'}</span><Tag tone={s.active?'green':'gray'}>{s.active?'Activa':'Inactiva'}</Tag><Link to={profileLink(c!.id,s.id)}>Ver perfil <ArrowRight size={15}/></Link></div></Card>)}</div>:
      <Card><Table head={['Estudiante','Identificador','Matrícula','']} >{res.data.items.map(s=><tr key={s.id}><td><span className="person-cell"><Avatar name={s.name} src={photo(c!.id,s)}/><strong>{s.name}</strong></span></td>
        <td>{s.academicCode||'—'}</td><td><Tag tone={s.active?'green':'gray'}>{s.active?'Activa':'Inactiva'}</Tag></td><td><Link to={profileLink(c!.id,s.id)}>Ver perfil</Link></td></tr>)}</Table></Card>}
      <Pager page={page} size={res.data.size} total={res.data.total} set={setPage}/></>}
  </>
}
export function StudentProfile() {
  const path=useParams(), id=Number(path.id), sid=Number(path.student)
  const res=useApi<Profile>('/cursos/'+id+'/estudiantes/'+sid+'/seguimiento'), [filter,setFilter]=useState('')
  if(res.isPending) return <Loading/>
  if(res.isError) return <ErrorBox error={res.error}/>
  const p=res.data
  return <><Link to={coursePath('estudiantes',id)} className="back-link">Estudiantes</Link>
    <Heading title={p.student.name} description={p.course.name+' · '+(p.course.period||'Sin período informado')} actions={<>
      <MoodleSync course={p.course} key={p.course.id}/>
      <Link className="button secondary" to={coursePath('informes',id,sid)}><FileIcon/>Informe</Link>
      <Link className="button primary" to={coursePath('asistente',id,sid)}><Sparkles size={16}/>Analizar con UTAIA Assistant</Link></>}/>
    <Card className="profile-overview"><Avatar name={p.student.name} src={photo(id,p.student)} large/><div><span>Identificador</span><strong>{p.student.academicCode||'No disponible'}</strong></div>
      <div><span>Promedio UTAIA</span><strong>{p.average==null?'Sin datos':num(p.average)+' / 10'}</strong></div>
      <div><span>Nota oficial de Moodle</span><strong>{p.official?.grade==null?'Sin datos':num(p.official.grade)+' / '+num(p.official.max,0)}</strong></div>
      <div><span>Progreso registrado</span><strong>{p.progress==null?'Sin datos':num(p.progress)+' %'}</strong></div>
      {p.moodleLink&&<a className="button secondary" href={p.moodleLink} target="_blank" rel="noreferrer">Ver en Moodle <ExternalLink size={14}/></a>}</Card>
    {p.evaluation&&<Card title="Desglose por parciales"><PartialBreakdown score={p.evaluation}/></Card>}
    <div className="dashboard-grid"><Card title="Evolución de notas" description="Calificaciones normalizadas · escala de 0 a 10"><Chart data={p.trend} id="individual"/></Card>
      <Card title="Estado de las actividades"><div className="state-list">{Object.entries(p.states).map(([state,n])=><div key={state}><Tag tone={statusTone(state)}>{state}</Tag><strong>{n}</strong></div>)}</div>
        {p.late!=null&&<p className="muted">{p.late} atrasadas · {p.pending??0} pendientes registradas</p>}</Card></div>
    <Card title="Historial de actividades" actions={<select aria-label="Estado de actividad" value={filter} onChange={e=>setFilter(e.target.value)}><option value="">Todos los estados</option>
      {Object.keys(p.states).map(s=><option key={s}>{s}</option>)}</select>}>
      <Table head={['Actividad','Fecha de evaluación','Fecha límite','Calificación','Estado']}>{p.activities.filter(a=>!filter||a.state===filter).map(a=><tr key={a.id}>
        <td>{a.moodleLink?<a href={a.moodleLink} target="_blank" rel="noreferrer">{a.name}</a>:<strong>{a.name}</strong>}<small>{labelType(a.type)}</small></td><td>{date(a.date)}</td><td>{date(a.due)}</td>
        <td>{a.displayGrade||(a.grade==null?(a.gradeKnown?'Sin dato':'No disponible'):num(a.grade)+' / '+num(a.max,0))}</td><td><Tag tone={statusTone(a.state)}>{a.state}</Tag></td></tr>)}</Table>
      <Source data={p.data}/></Card>
    <div className="dashboard-grid"><Card title="Alertas del estudiante">{p.alerts.length?<ul className="simple-list">{p.alerts.map(a=><li key={a.id}><div><strong>{a.rule}</strong><small>{a.activity}</small></div><Tag tone={statusTone(a.state)}>{a.state}</Tag></li>)}</ul>:<Empty title="Sin alertas registradas"/>}</Card>
      <Card title="Recomendaciones" actions={<Link to={coursePath('recomendaciones',id,sid)}>Revisar</Link>}>{p.recommendations.length?<ul className="simple-list">{p.recommendations.map(a=><li key={a.id}>{a.action}</li>)}</ul>:<Empty title="Sin recomendaciones registradas"/>}</Card></div></>
}
function FileIcon(){return <ClipboardList size={16}/>}
export function Grades() {
  const selection=useCourse(), c=selection.course
  const [page,setPage]=useState(1),[student,setStudent]=useState(''),[activity,setActivity]=useState('')
  const [part,setPart]=useState(''),[component,setComponent]=useState(''),[gradeState,setGradeState]=useState('')
  const prefix=c?'/cursos/'+c.id:undefined
  const book=useApi<EvaluationBook>(prefix&&!c?.demo?prefix+'/evaluacion'+params({studentId:student,part,component,state:gradeState}):undefined)
  const grades=useApi<Page<Grade>&{data:Notice}>(prefix?prefix+'/calificaciones'+params({page,size:20,studentId:student,activityId:activity}):undefined)
  const a=useApi<{items:Activity[]}>(prefix?prefix+'/actividades':undefined)
  const people=useApi<Page<Student>>(prefix?prefix+'/estudiantes?size=100':undefined)
  return <><Heading title="Calificaciones" description="Consulta los parciales, las ponderaciones y la escala original de Moodle." actions={<><MoodleSync course={c} key={c?.id}/><CoursePicker value={{...selection,select(id){setPage(1);setStudent('');setActivity('');setPart('');setComponent('');setGradeState('');selection.select(id)}}}/></>}/>
    <div className="filters"><select aria-label="Estudiante" value={student} onChange={e=>{setStudent(e.target.value);setPage(1);setGradeState('')}}><option value="">Todos los estudiantes</option>
      {(book.data?.structured&&!student?book.data.students:people.data?.items)?.map(s=><option key={s.id} value={s.id}>{s.name}</option>)}</select>
      {book.data?.structured?<><select aria-label="Parcial" value={part} onChange={e=>setPart(e.target.value)}><option value="">Todos los parciales</option><option value="1">Primer parcial</option><option value="2">Segundo parcial</option></select>
      <select aria-label="Componente" value={component} onChange={e=>setComponent(e.target.value)}><option value="">Todos los componentes</option><option>ACD</option><option>APE</option><option>AA</option></select>
      {!!student&&<select aria-label="Estado de calificación" value={gradeState} onChange={e=>setGradeState(e.target.value)}><option value="">Todos los estados</option>{['Calificada','Pendiente de calificar','Sin entrega','Todavía no habilitada','Pendiente','No disponible'].map(x=><option key={x}>{x}</option>)}</select>}</>:
      <select aria-label="Ítem" value={activity} onChange={e=>{setActivity(e.target.value);setPage(1)}}><option value="">Todos los ítems</option>{a.data?.items.filter(x=>x.max!=null).map(s=><option key={s.id} value={s.id}>{s.name}</option>)}</select>}
      {prefix&&<a className="button secondary" href={'/api'+prefix+'/calificaciones/descarga'}><Download size={15}/>Exportar CSV</a>}</div>
    {book.data?.structured?<Card title={book.data.details?'Desglose de calificaciones':'Libro de calificaciones'}>
      <div className="evaluation-summary">{[['Primer parcial',book.data.group.first],['Segundo parcial',book.data.group.second],['Nota final',book.data.group.final]].map(([label,value])=><div key={label}><span>Promedio grupal · {label}</span><strong>{gradePoint(typeof value==='number'?value:null)}</strong></div>)}</div>
      {book.data.details?<PartialBreakdown score={book.data.details}/>:<><Table head={['Estudiante','Primer parcial','Segundo parcial','Nota final','Pendientes']}>
        {book.data.students.map(row=><tr key={row.id}><td><button className="button subtle" onClick={()=>setStudent(String(row.id))}>{row.name}</button></td>
          <td>{gradePoint(row.first)}</td><td>{gradePoint(row.second)}</td><td>{gradePoint(row.final)}</td><td>{row.pending}</td></tr>)}
      </Table>{(part||component)&&<Table head={['Actividad del filtro','Parcial','Componente','Promedio / 10','Notas','Sin entrega','Por calificar']}>
        {book.data.activities.map(row=><tr key={row.id}><td>{row.name}</td><td>{row.part??'—'}</td><td>{row.component??'—'}</td>
          <td>{num(row.average,2)}</td><td>{row.gradeCount}</td><td>{row.pending??'—'}</td><td>{row.ungraded??'—'}</td></tr>)}
      </Table>}</>}<Source data={book.data.data}/></Card>:
    !c&&!selection.list.isPending?<Card><Empty title="Aún no hay cursos"/></Card>:grades.isPending?<Loading/>:grades.isError?<ErrorBox error={grades.error}/>:<Card>
      {grades.data.items.length?<Table head={['Estudiante','Actividad','Nota','Escala máxima','Estado','Fecha']}>{grades.data.items.map(g=><tr key={g.studentId+':'+g.activityId}>
        <td><Link to={profileLink(c!.id,g.studentId)}>{g.student}</Link></td><td>{g.activity}{g.official&&<small>Nota oficial de Moodle</small>}</td><td>{g.displayGrade||(g.grade==null?'Sin dato':num(g.grade))}</td><td>{num(g.max,0)}</td>
        <td><Tag tone={statusTone(g.state)}>{g.state}</Tag></td><td>{date(g.date)}</td></tr>)}</Table>:<Empty title="No hay calificaciones para esta selección"/>}
      <Pager page={page} size={grades.data.size} total={grades.data.total} set={setPage}/><Source data={grades.data.data}/></Card>}</>
}
export function Activities() {
  const selection=useCourse(),c=selection.course,[q,setQ]=useState(''),[type,setType]=useState('')
  const rows=useApi<{items:Activity[];data:Notice}>(c?'/cursos/'+c.id+'/actividades'+params({q,type}):undefined)
  return <><Heading title="Actividades" description="Revisa fechas límite, entregas y finalización." actions={<CoursePicker value={selection}/>}/>
    <div className="filters"><label className="search-field"><Search size={16}/><input aria-label="Buscar actividad" placeholder="Buscar actividad" value={q} onChange={e=>setQ(e.target.value)}/></label>
      <select aria-label="Tipo de actividad" value={type} onChange={e=>setType(e.target.value)}><option value="">Todos los tipos</option><option value="assign">Tareas</option><option value="quiz">Cuestionarios</option><option value="page">Contenidos</option><option value="resource">Recursos</option></select></div>
    {!c&&!selection.list.isPending?<Card><Empty title="Aún no hay cursos"/></Card>:rows.isPending?<Loading/>:rows.isError?<ErrorBox error={rows.error}/>:<Card>
      {rows.data.items.length?<Table head={['Actividad','Tipo','Vencimiento','Completadas','Sin entrega','Por calificar','Moodle']}>{rows.data.items.map(a=><tr key={a.id}>
        <td><strong>{a.name}</strong></td><td><Tag>{labelType(a.type)}</Tag></td><td>{date(a.due)}</td><td>{a.stats.complete??'—'}{a.stats.completionCount>0?' / '+a.stats.completionCount:''}</td>
        <td>{a.stats.pending??'—'}</td><td>{a.stats.ungraded??'—'}</td><td>{a.moodleLink?<a href={a.moodleLink} target="_blank" rel="noreferrer" aria-label={'Abrir '+a.name+' en Moodle'}><ExternalLink size={16}/></a>:'—'}</td></tr>)}</Table>:<Empty/>}
      <Source data={rows.data.data}/></Card>}</>
}
export function GroupAnalysis() {
  const selection=useCourse(),c=selection.course, [from,setFrom]=useState(''),[to,setTo]=useState(''),[other,setOther]=useState(''),[compare,setCompare]=useState(false)
  const [saveError,setSaveError]=useState<unknown>(), [saving,setSaving]=useState(false)
  const prefix=c?'/cursos/'+c.id:undefined
  const analytic=useApi<Group>(prefix?prefix+'/analisis-grupal'+params({from,to:to?to+'T23:59:59-05:00':''}):undefined)
  const second=useApi<{first:{course:Course;metric:Metrics};second:{course:Course;metric:Metrics}}>(compare&&prefix&&other?prefix+'/comparacion?other='+other:undefined)
  const group=analytic.data
  async function save(form:HTMLFormElement) {
    if(!prefix)return
    setSaving(true);setSaveError(undefined)
    const f=new FormData(form)
    try{await write(prefix+'/analisis-grupal/parametros','PUT',{lowThreshold:Number(f.get('low')),minimumGrades:Number(f.get('min'))});await analytic.refetch()}
    catch(error){setSaveError(error)} finally{setSaving(false)}
  }
  return <><Heading title="Analítica grupal" description="Compara actividades y detecta dónde reforzar el aprendizaje." actions={<CoursePicker value={{...selection,select(id){setCompare(false);setOther('');selection.select(id)}}}/>}/>
    <EvaluationSummary course={c}/>
    <div className="filters"><label>Desde <input aria-label="Desde" type="date" value={from} onChange={e=>setFrom(e.target.value)}/></label><label>Hasta <input aria-label="Hasta" type="date" value={to} onChange={e=>setTo(e.target.value)}/></label></div>
    {!c&&!selection.list.isPending?<Card><Empty title="Aún no hay cursos"/></Card>:analytic.isPending?<Loading/>:analytic.isError?<ErrorBox error={analytic.error}/>:group&&<>
      <div className="dashboard-grid"><Card title="Tendencia del curso" description="Promedio por evaluación · escala de 0 a 10"><Chart data={group.trend} id="grupal"/></Card>
        <Card title="Distribución del curso" description="Promedios por rango"><Distribution data={group.distribution}/></Card></div>
      <Card title="Resultados por actividad" description={'Umbral '+num(group.lowThreshold)+' / 10 · mínimo de '+group.minimumGrades+' notas'}>
        <Table head={['Actividad','Promedio / 10','Cobertura','Sin entrega','Por calificar','Hallazgo']}>{group.items.map(a=><tr key={a.id}><td><strong>{a.name}</strong><small>{labelType(a.type)}</small></td>
          <td>{num(a.average)}</td><td>{a.gradeCount} / {group.students}</td><td>{a.pending??'—'}</td><td>{a.ungraded??'—'}</td><td><Tag tone={a.low?'red':a.insufficient?'gray':'green'}>{a.insufficient?'Datos insuficientes':a.low?'Oportunidad de refuerzo':'Sobre el umbral'}</Tag></td></tr>)}</Table>
        {group.items.length===0&&<Empty title="Sin actividades para estas fechas"/>}
        <Source data={group.data}/></Card>
      <div className="dashboard-grid"><Card title="Mapa de cobertura" description="Disponibilidad de notas y finalización informada"><div className="heatmap">
        {group.heatmap.map(a=><div key={a.id}><span>{a.name}</span><b style={{backgroundColor:'rgba(153,27,27,'+(.06+a.coverage/290)+')'}}>{a.coverage} %</b>
          <b style={{backgroundColor:'rgba(234,179,8,'+(.06+(a.completion??0)/250)+')'}}>{a.completion==null?'—':a.completion+' %'}</b></div>)}
        </div></Card><Card title="Parámetros del análisis" className="narrow-card">
          <form className="form" key={c?.id+':'+group.minimumGrades+':'+group.lowThreshold} onSubmit={e=>{e.preventDefault();void save(e.currentTarget)}}>
            <label>Umbral de refuerzo<input name="low" type="number" min="0" max="10" step=".1" required defaultValue={group.lowThreshold}/></label>
            <label>Mínimo de calificaciones<input name="min" type="number" min="1" max="1000" required defaultValue={group.minimumGrades}/></label>
            {saveError!==undefined&&<ErrorBox error={saveError}/>}<button className="button primary" disabled={saving}>Guardar parámetros</button></form></Card></div>
      <Card title="Comparación de períodos" description="Compara el mismo curso entre períodos disponibles.">
        <div className="filters"><select aria-label="Segundo período" value={other} onChange={e=>{setOther(e.target.value);setCompare(false)}}><option value="">Selecciona un período compatible</option>
          {selection.courses.filter(x=>x.id!==c?.id&&x.code===c?.code&&x.period&&x.period!==c?.period&&x.demo===c?.demo).map(x=><option key={x.id} value={x.id}>{x.period}</option>)}</select>
          <button className="button secondary" disabled={!other} onClick={()=>setCompare(true)}>Comparar períodos</button></div>
        {compare&&second.isFetching?<Loading/>:second.isError?<ErrorBox error={second.error}/>:second.data&&<div className="two-columns">{[second.data.first,second.data.second].map(s=><div className="compare-box" key={s.course.id}><strong>{s.course.period}</strong><b>{num(s.metric.average)} / 10</b><span>{s.metric.graded} estudiantes con promedio</span></div>)}</div>}
      </Card></>}
  </>
}
