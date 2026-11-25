import { useEffect, useState } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import { Link, useNavigate } from 'react-router-dom'
import { ArrowRight, Check, CircleHelp, ClipboardList, DatabaseZap, ExternalLink, KeyRound, RefreshCw, Settings2, ShieldCheck, Sparkles, Users } from 'lucide-react'
import { date, params, useApi, write } from './api'
import { useUser } from './App'
import { Avatar, Busy, Card, Dialog, Empty, ErrorBox, Feedback, Heading, Loading, Pager, statusTone, Table, Tag } from './ui'
import type { AgentHealth, AuditRow, AuthUser, Course, MoodleState, Page, SyncRun } from './types'

export function AdminHome() {
  const moodle=useApi<MoodleState>('/moodle/estado'),ai=useApi<AgentHealth>('/agente/estado',15000)
  const people=useApi<Page<AuthUser>>('/usuarios?size=1'),courses=useApi<Page<Course>>('/cursos?size=1')
  const sync=useApi<Page<SyncRun>>('/moodle/sincronizaciones?size=1')
  return <><Heading title="Administración" description="Gestiona el acceso y comprueba la disponibilidad de los servicios."/>
    <section className="hero admin-hero"><div className="hero-text"><div className="hero-kicker"><span/>Espacio administrativo</div><h2>Operación académica</h2>
      <p>Configuración, datos y permisos</p><Link className="hero-link" to="/moodle">Gestionar Moodle <ArrowRight size={16}/></Link></div>
      <div className="hero-art" aria-hidden="true"><i className="hero-path one"/><i className="hero-path two"/><i className="hero-path three"/><div className="hero-symbol"><ShieldCheck size={58} strokeWidth={1.4}/></div></div></section>
    <div className="cards-grid">
      <Card title="Moodle" actions={<span className="metric-icon rose"><DatabaseZap size={20}/></span>}><Tag tone={statusTone(moodle.data?.status||'')}>{moodle.data?.status||'Cargando'}</Tag><p>{moodle.data?.name||'Instancia de origen'}</p><Link to="/moodle" className="card-link">Configurar Moodle <ArrowRight size={15}/></Link></Card>
      <Card title="UTAIA Assistant" actions={<span className="metric-icon gold"><Sparkles size={20}/></span>}><Tag tone={ai.data?.available?'green':'gray'}>{ai.data?.available?'Disponible':'No disponible'}</Tag><p>{ai.data?.model||'Modelo local'}</p><Link to="/asistente" className="card-link">Abrir asistente <ArrowRight size={15}/></Link></Card>
      <Card title="Última sincronización" actions={<span className="metric-icon green"><RefreshCw size={20}/></span>}><Tag tone={statusTone(sync.data?.items[0]?.status||'')}>{sync.data?.items[0]?.status||'Sin historial'}</Tag><p>{date(sync.data?.items[0]?.finished,true)}</p><Link to="/sincronizacion" className="card-link">Ver sincronización <ArrowRight size={15}/></Link></Card>
    </div>
    <div className="dashboard-grid"><Card title="Usuarios y permisos" description={String(people.data?.total??'—')+' cuentas · '+String(courses.data?.total??'—')+' cursos visibles'}>
      <Link className="button secondary" to="/usuarios"><Users size={16}/>Administrar accesos</Link></Card>
      <Card title="Auditoría" description="Seguimiento de operaciones y accesos."><Link className="button secondary" to="/auditoria"><ClipboardList size={16}/>Consultar registro</Link></Card></div>
  </>
}
export function MoodleConfig() {
  const state=useApi<MoodleState>('/moodle/estado')
  const [busy,setBusy]=useState(''),[error,setError]=useState<unknown>(),[message,setMessage]=useState('')
  async function operate(mode:string,data?:unknown) {
    setBusy(mode);setError(undefined);setMessage('')
    try {
      if(mode==='save'){await write('/moodle/configuracion','PUT',data);setMessage('Configuración guardada.')}
      else {const result=await write<{message:string}>('/moodle/verificar','POST');setMessage(result.message)}
    } catch(e){setError(e)} finally {await state.refetch();setBusy('')}
  }
  return <><Heading title="Configuración Moodle" description="Conecta UTAIA con una instancia autorizada de Moodle."/>
    {state.isPending?<Loading/>:state.isError?<ErrorBox error={state.error}/>:<div className="dashboard-grid">
      <Card title="Conexión de servicios web" description="La URL debe estar autorizada en la configuración del servidor.">
        <form className="form" key={String(state.data.url)+';'+String(state.data.intervalMinutes)} onSubmit={e=>{
          e.preventDefault();const form=e.currentTarget,f=new FormData(form)
          void operate('save',{url:f.get('url'),token:f.get('token'),intervalMinutes:Number(f.get('interval'))})
          const token=form.elements.namedItem('token');if(token instanceof HTMLInputElement)token.value=''
        }}>
          <label>URL base de Moodle<input type="url" placeholder="https://moodle.ejemplo.edu" name="url" required defaultValue={state.data.url||''}/></label>
          <label>Token técnico<input type="password" name="token" autoComplete="new-password" maxLength={254} placeholder={state.data.configured?'•••••••• · token guardado':'Introduce un token REST'}/></label>
          <label>Frecuencia automática en minutos<input type="number" name="interval" min="0" max="10080" required defaultValue={state.data.intervalMinutes}/><small>Usa 0 para solo manual, o entre 15 y 10 080 minutos.</small></label>
          <div className="form-actions"><button className="button primary" disabled={!!busy}>{busy==='save'?<Busy>Guardando</Busy>:'Guardar configuración'}</button>
            <button className="button secondary" type="button" disabled={!state.data.configured||!!busy} onClick={()=>operate('verify')}>{busy==='verify'?<Busy>Verificando</Busy>:<><Check size={17}/>Verificar conexión</>}</button></div>
          {message&&<Feedback>{message}</Feedback>}{error!==undefined&&<ErrorBox error={error}/>}
        </form>
      </Card>
      <Card title="Estado de conexión" actions={<span className="metric-icon rose"><Settings2 size={19}/></span>}>
        <Tag tone={statusTone(state.data.status)}>{state.data.status}</Tag>
        <dl className="detail-list"><dt>Sitio</dt><dd>{state.data.name||'No disponible'}</dd><dt>Versión Moodle</dt><dd>{state.data.version||'No disponible'}</dd>
          <dt>Última verificación</dt><dd>{date(state.data.checkedAt,true)}</dd></dl>
        {state.data.url&&<a href={state.data.url} target="_blank" rel="noreferrer" className="button secondary">Abrir Moodle <ExternalLink size={15}/></a>}
        {state.data.functions.length>0&&<details className="capability"><summary>{state.data.functions.length} funciones REST habilitadas</summary>
          <ul>{state.data.functions.map(f=><li key={f}>{f}</li>)}</ul></details>}
      </Card>
    </div>}
  </>
}
export function SyncHistory() {
  const [page,setPage]=useState(1),[course,setCourse]=useState(''),[busy,setBusy]=useState(false),[error,setError]=useState<unknown>(),[detail,setDetail]=useState<SyncRun|null>(null)
  const courses=useApi<Page<Course>>('/cursos?size=100'),setup=useApi<MoodleState>('/moodle/estado')
  const rows=useApi<Page<SyncRun>>('/moodle/sincronizaciones'+params({page,size:12}),2200)
  const run=rows.data?.items.find(x=>x.status==='En curso'||x.status==='En cola')
  async function start(){
    setBusy(true);setError(undefined)
    try{await write('/moodle/sincronizar','POST',{courseId:course?Number(course):null});setPage(1);await rows.refetch()}
    catch(e){setError(e)}finally{setBusy(false)}
  }
  return <><Heading title="Sincronización" description="Actualiza los datos de Moodle y revisa los resultados de cada ejecución."/>
    <Card title="Importar datos de Moodle" description={setup.data?.intervalMinutes?'Sincronización automática cada '+setup.data.intervalMinutes+' minutos.':'Sincronización manual.'}
      actions={<span className="metric-icon rose"><DatabaseZap size={20}/></span>}>
      <div className="filters"><select aria-label="Cursos por sincronizar" value={course} onChange={e=>setCourse(e.target.value)}><option value="">Todos los cursos de Moodle</option>
        {courses.data?.items.filter(c=>!c.demo).map(c=><option key={c.id} value={c.id}>{c.name}</option>)}</select>
        <button className="button primary" disabled={!setup.data?.configured||busy||!!run} onClick={start}>{busy?<Busy>Iniciando</Busy>:<><RefreshCw size={16}/>Sincronizar</>}</button>
        {!setup.data?.configured&&<Link to="/moodle">Configurar Moodle</Link>}</div>
      {run&&<div className="sync-progress"><strong>{run.stage}</strong><progress aria-label="Progreso de sincronización" value={run.total?run.processed:undefined} max={run.total||1}/><span>{run.processed} de {run.total||'—'} cursos procesados</span></div>}
      {error!==undefined&&<ErrorBox error={error}/>}
    </Card>
    {rows.isPending?<Loading/>:rows.isError?<ErrorBox error={rows.error}/>:<Card title="Historial de sincronización">
      {rows.data.items.length?<Table head={['Inicio','Estado','Nuevos','Actualizados','Omitidos','Duración','']} >{rows.data.items.map(r=><tr key={r.id}>
        <td>{date(r.started,true)}</td><td><Tag tone={statusTone(r.status)}>{r.status}</Tag></td><td>{r.created}</td><td>{r.updated}</td><td>{r.skipped}</td>
        <td>{r.durationMs!=null?(r.durationMs/1000).toFixed(1)+' s':'—'}</td><td><button className="button subtle" onClick={()=>setDetail(r)}>Ver detalle</button></td></tr>)}</Table>:<Empty title="Aún no hay sincronizaciones"/>}
      <Pager page={page} size={rows.data.size} total={rows.data.total} set={setPage}/></Card>}
    {detail&&<Dialog title="Detalle de sincronización" close={()=>setDetail(null)}>
      <Tag tone={statusTone(detail.status)}>{detail.status}</Tag><dl className="detail-list"><dt>Inicio</dt><dd>{date(detail.started,true)}</dd>
        <dt>Fin</dt><dd>{date(detail.finished,true)}</dd><dt>Estudiantes procesados</dt><dd>{detail.students}</dd><dt>Calificaciones</dt><dd>{detail.grades}</dd></dl>
      {detail.errors.length?<ul className="error-list">{detail.errors.map((e,i)=><li key={i}>{e}</li>)}</ul>:<p>Sin incidencias registradas.</p>}
    </Dialog>}
  </>
}
export function Audit() {
  const [p,setP]=useState(1),[q,setQ]=useState(''),[type,setType]=useState(''),[result,setResult]=useState(''),[from,setFrom]=useState(''),[to,setTo]=useState('')
  const logs=useApi<Page<AuditRow>&{types:string[]}>('/auditoria'+params({q,type,result,from:from?from+'T00:00:00-05:00':'',to:to?to+'T23:59:59-05:00':'',page:p,size:16}))
  return <><Heading title="Auditoría" description="Consulta operaciones, decisiones de acceso y herramientas del asistente."/>
    <div className="filters"><input aria-label="Buscar eventos" placeholder="Buscar eventos" value={q} onChange={e=>{setQ(e.target.value);setP(1)}}/>
      <select aria-label="Tipo de evento" value={type} onChange={e=>{setType(e.target.value);setP(1)}}><option value="">Todos los tipos</option>{logs.data?.types.map(x=><option key={x}>{x}</option>)}</select>
      <select aria-label="Resultado" value={result} onChange={e=>{setResult(e.target.value);setP(1)}}><option value="">Todos los resultados</option>{['Correcto','Denegado','Error','Exitosa','Con errores','Fallida'].map(x=><option key={x}>{x}</option>)}</select>
      <label>Desde<input type="date" value={from} onChange={e=>{setFrom(e.target.value);setP(1)}}/></label><label>Hasta<input type="date" value={to} onChange={e=>{setTo(e.target.value);setP(1)}}/></label></div>
    {logs.isPending?<Loading/>:logs.isError?<ErrorBox error={logs.error}/>:<Card title="Registro de eventos" description={logs.data.total+' resultados'}>
      {logs.data.items.length?<Table head={['Fecha','Usuario','Tipo','Detalle','Resultado','Duración']}>{logs.data.items.map(x=><tr key={x.id}><td>{date(x.date,true)}</td><td>{x.user}</td><td>{x.type}</td>
        <td>{x.detail}</td><td><Tag tone={statusTone(x.result)}>{x.result}</Tag></td><td>{x.durationMs} ms</td></tr>)}</Table>:<Empty/>}
      <Pager page={p} size={logs.data.size} total={logs.data.total} set={setP}/></Card>}
  </>
}
export function UsersAdmin() {
  const [p,setP]=useState(1),[q,setQ]=useState(''),[editor,setEditor]=useState<false|AuthUser|'new'>(false),[assignment,setAssignment]=useState<AuthUser|null>(null)
  const [busy,setBusy]=useState(false),[error,setError]=useState<unknown>(),[message,setMessage]=useState('')
  const users=useApi<Page<AuthUser>>('/usuarios'+params({q,page:p,size:12})),courses=useApi<Page<Course>>('/cursos?size=100')
  const assigned=useApi<number[]>(assignment?'/usuarios/'+assignment.id+'/asignaciones':undefined)
  const cache=useQueryClient()
  async function save(form:HTMLFormElement){
    const f=new FormData(form),id=typeof editor==='object'?editor.id:null
    setBusy(true);setError(undefined)
    try {
      await write('/usuarios'+(id?'/'+id:''),id?'PUT':'POST',{email:f.get('email'),name:f.get('name'),password:f.get('password'),role:f.get('role'),active:f.get('active')==='on'})
      setEditor(false);setMessage('Usuario guardado.');await users.refetch()
    }catch(e){setError(e)}finally{setBusy(false)}
  }
  async function change(courseId:number){
    if(!assignment)return
    setBusy(true);setError(undefined)
    try{await write('/usuarios/'+assignment.id+'/asignaciones/'+courseId,assigned.data?.includes(courseId)?'DELETE':'PUT')
      await assigned.refetch();await cache.invalidateQueries({queryKey:['api','/cursos?size=100']})}
    catch(e){setError(e)} finally{setBusy(false)}
  }
  return <><Heading title="Usuarios y permisos" description="Gestiona cuentas y los cursos asignados a cada docente."
    actions={<button className="button primary" onClick={()=>{setEditor('new');setError(undefined)}}><Users size={17}/>Crear usuario</button>}/>
    <div className="filters"><input aria-label="Buscar usuario" placeholder="Buscar por nombre o correo" value={q} onChange={e=>{setQ(e.target.value);setP(1)}}/></div>
    {message&&<Feedback>{message}</Feedback>}
    {users.isPending?<Loading/>:users.isError?<ErrorBox error={users.error}/>:<Card title="Cuentas del sistema">
      {users.data.items.length?<Table head={['Usuario','Correo','Rol','Estado','Acciones']}>{users.data.items.map(u=><tr key={u.id}>
        <td><span className="person-cell"><Avatar name={u.name}/><strong>{u.name}</strong></span></td><td>{u.email}</td><td>{u.role}</td><td><Tag tone={u.active?'green':'gray'}>{u.active?'Activa':'Inactiva'}</Tag></td>
        <td><div className="row-actions"><button className="button subtle" onClick={()=>{setEditor(u);setError(undefined)}}>Editar</button>{u.role==='Docente'&&u.active&&
          <button className="button subtle" onClick={()=>{setAssignment(u);setError(undefined)}}>Asignar cursos</button>}</div></td></tr>)}</Table>:<Empty/>}
      <Pager page={p} size={users.data.size} total={users.data.total} set={setP}/></Card>}
    {editor&&<Dialog title={editor==='new'?'Crear usuario':'Editar usuario'} close={()=>setEditor(false)}><form className="form" onSubmit={e=>{e.preventDefault();void save(e.currentTarget)}}>
      <label>Nombre<input name="name" required maxLength={120} defaultValue={editor==='new'?'':editor.name}/></label>
      <label>Correo<input name="email" type="email" required disabled={editor!=='new'} maxLength={254} defaultValue={editor==='new'?'':editor.email}/></label>
      <label>{editor==='new'?'Contraseña inicial':'Nueva contraseña (opcional)'}<input type="password" name="password" autoComplete="new-password" minLength={12} maxLength={128} required={editor==='new'}/></label>
      <label>Rol<select name="role" defaultValue={editor==='new'?'Docente':editor.role}><option>Docente</option><option>Administrador</option></select></label>
      <label className="tick"><input type="checkbox" name="active" defaultChecked={editor==='new'||editor.active}/>Cuenta activa</label>
      {error!==undefined&&<ErrorBox error={error}/>}<button className="button primary" disabled={busy}>{busy?<Busy>Guardando</Busy>:'Guardar usuario'}</button>
    </form></Dialog>}
    {assignment&&<Dialog title={'Cursos de '+assignment.name} close={()=>setAssignment(null)}>{error!==undefined&&<ErrorBox error={error}/>}
      {assigned.isPending||courses.isPending?<Loading/>:assigned.isError?<ErrorBox error={assigned.error}/>:courses.isError?<ErrorBox error={courses.error}/>:!courses.data?.items.length?<Empty title="Aún no hay cursos"/>:
        <ul className="simple-list">{courses.data.items.map(c=><li key={c.id}><div><strong>{c.name}</strong><small>{c.period||'Sin período informado'}</small></div>
          <button className="button secondary" disabled={busy} onClick={()=>change(c.id)}>{assigned.data?.includes(c.id)?'Retirar':'Asignar'}</button></li>)}</ul>}</Dialog>}
  </>
}
export function ProfileSettings() {
  const user=useUser(),cache=useQueryClient(),navigate=useNavigate(),[density,setDensity]=useState(user.settings?.density||'normal')
  const [message,setMessage]=useState(''),[error,setError]=useState<unknown>(),[busy,setBusy]=useState(false)
  useEffect(()=>setDensity(user.settings?.density||'normal'),[user.settings?.density])
  async function setPrefs(){
    setBusy(true);setError(undefined);setMessage('')
    try{const p=await write<AuthUser>('/auth/preferencias','PUT',{density});cache.setQueryData(['api','/auth/me'],p);setMessage('Preferencias guardadas.')}
    catch(e){setError(e)}finally{setBusy(false)}
  }
  async function password(form:HTMLFormElement){
    const f=new FormData(form)
    setBusy(true);setError(undefined);setMessage('')
    try{await write('/auth/contrasena','PUT',{current:f.get('current'),new:f.get('new')});cache.setQueryData(['api','/auth/me'],null);cache.removeQueries({predicate:q=>q.queryKey[1]!=='/auth/me'});navigate('/login')}
    catch(e){setError(e)}finally{setBusy(false)}
  }
  return <><Heading title="Mi perfil" description="Consulta tu cuenta y administra tus preferencias."/>
    <div className="dashboard-grid"><Card title="Información de cuenta"><div className="person-cell"><Avatar name={user.name} large/><div><strong>{user.name}</strong><p className="muted">{user.email}</p><Tag>{user.role}</Tag></div></div>
      <form className="form profile-form" onSubmit={e=>{e.preventDefault();void setPrefs()}}><label>Densidad de tablas<select value={density} onChange={e=>setDensity(e.target.value)}><option value="normal">Cómoda</option><option value="compacta">Compacta</option></select></label>
        <button className="button secondary" disabled={busy}>Guardar preferencias</button></form></Card>
      <Card title="Cambiar contraseña" actions={<span className="metric-icon rose"><KeyRound size={18}/></span>}><form className="form" onSubmit={e=>{e.preventDefault();void password(e.currentTarget)}}>
        <label>Contraseña actual<input name="current" type="password" required autoComplete="current-password"/></label>
        <label>Contraseña nueva<input name="new" type="password" minLength={12} maxLength={128} required autoComplete="new-password"/></label>
        <button className="button primary" disabled={busy}>Actualizar contraseña</button></form></Card></div>
    {message&&<Feedback>{message}</Feedback>}{error!==undefined&&<ErrorBox error={error}/>}</>
}
const faqs=[
  ['¿Cómo se calcula el promedio?','UTAIA normaliza las calificaciones numéricas a una escala de diez, utiliza los pesos cuando están disponibles para los ítems elegibles y excluye valores ausentes. La calificación oficial figura en el perfil individual.'],
  ['¿Qué significa «Sin dato»?','Moodle no informó calificación para ese ítem. Una calificación igual a cero se muestra explícitamente como 0.'],
  ['¿Cómo se activa una alerta?','Una regla del curso compara un indicador verificable con un umbral. Abre la evidencia para revisar la actividad, la fecha y el valor observado.'],
  ['¿Qué puede hacer el asistente?','Consulta datos del curso autorizado y devuelve hechos, inferencias y propuestas. Los resultados y vínculos provienen de las herramientas y requieren revisión docente.'],
  ['¿Qué hago si faltan datos?','Consulta la fecha y fuente al pie de la pantalla. Administración puede verificar permisos y volver a sincronizar Moodle.'],
]
export function Help(){
  return <><Heading title="Ayuda y recursos" description="Conoce los indicadores y los recorridos de UTAIA."/><Card title="Preguntas frecuentes" actions={<CircleHelp size={21}/>}>
    <div className="faq">{faqs.map(([q,a])=><details key={q}><summary>{q}</summary><p>{a}</p></details>)}</div></Card>
    <div className="dashboard-grid"><Card title="Consulta tus cursos"><Link className="card-link" to="/cursos">Abrir mis cursos <ArrowRight size={15}/></Link></Card>
      <Card title="Consulta al asistente"><Link className="card-link" to="/asistente">Abrir UTAIA Assistant <ArrowRight size={15}/></Link></Card></div></>
}
