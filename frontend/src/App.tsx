import { createContext, useContext, useEffect, useState, type ReactNode } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import { Link, NavLink, Navigate, Outlet, Route, Routes, useLocation, useNavigate, useParams, useSearchParams } from 'react-router-dom'
import { Activity, ArrowRight, Bell, BookOpen, ChartNoAxesCombined, ChevronDown, CircleHelp, ClipboardList, DatabaseZap, FileText, GraduationCap,
  LayoutDashboard, LogOut, Mail, Menu, PanelLeftClose, Search, Settings2, ShieldCheck, Sparkles, Users, X } from 'lucide-react'
import {useForm} from 'react-hook-form'
import {z} from 'zod'
import { params, useApi, write } from './api'
import { Avatar, Brand, Busy, Empty, ErrorBox, Heading, Loading, Tag } from './ui'
import type { AuthUser, Course, Page, Alert } from './types'
import { Dashboard, Courses, Students, StudentProfile, Grades, Activities, GroupAnalysis } from './Academic'
import { Alerts, Recommendations, Reports } from './Workflows'
import { AdminHome, MoodleConfig, SyncHistory, Audit, UsersAdmin, ProfileSettings, Help } from './Admin'
import { Assistant } from './Assistant'
import { Notifications, SmtpAdmin } from './Notifications'

const Auth = createContext<AuthUser | null>(null)
export const useUser = () => useContext(Auth)!
const headName: Record<string,string> = {
  inicio:'Vista general', cursos:'Mis cursos', estudiantes:'Estudiantes', calificaciones:'Calificaciones', actividades:'Actividades', analitica:'Analítica grupal',
  alertas:'Alertas académicas', asistente:'UTAIA Assistant', recomendaciones:'Recomendaciones', informes:'Informes', admin:'Administración',
  usuarios:'Usuarios y permisos', moodle:'Configuración Moodle', sincronizacion:'Sincronización', auditoria:'Auditoría', perfil:'Mi perfil', ayuda:'Ayuda',
  notificaciones:'Notificaciones', correo:'Configuración de correo'
}
const mainLinks = [
  ['inicio',LayoutDashboard],['cursos',BookOpen],['estudiantes',Users],['calificaciones',ClipboardList],
  ['actividades',Activity],['analitica',ChartNoAxesCombined],['alertas',Bell]
] as const
const supportLinks=[['recomendaciones',GraduationCap],['informes',FileText]] as const
const adminLinks=[['admin',ShieldCheck],['usuarios',Users],['moodle',Settings2],['sincronizacion',DatabaseZap],['auditoria',ClipboardList],['correo',Mail]] as const

export function useCourse() {
  const [search,setSearch]=useSearchParams()
  const list=useApi<Page<Course>>('/cursos?size=100')
  const id=Number(search.get('curso'))
  const courses=list.data?.items??[]
  const course=courses.find(c=>c.id===id)??courses[0]
  function select(next:number) {
    setSearch(previous=>{ const changed=new URLSearchParams(previous);changed.set('curso',String(next));changed.delete('estudiante');return changed })
  }
  return { course,courses,list,select }
}
export function CoursePicker({value}: {value:ReturnType<typeof useCourse>}) {
  return <label className="course-picker"><BookOpen size={16}/><select aria-label="Curso activo" value={value.course?.id??''}
    onChange={event=>value.select(Number(event.target.value))}><option value="" disabled>Selecciona un curso</option>{value.courses.map(c=>
    <option key={c.id} value={c.id}>{c.name}{c.period?' · '+c.period:''}</option>)}</select><ChevronDown size={15}/></label>
}
export const coursePath=(page:string,id?:number,studentId?:number) => '/'+page+params({curso:id,estudiante:studentId})
const permission=(node:ReactNode, user:AuthUser) => user.role==='Administrador'?node:<Navigate to="/inicio" replace/>

export function App() {
  const user=useApi<AuthUser>('/auth/me')
  const client=useQueryClient()
  useEffect(()=>{
    const session=()=>{
      client.setQueryData(['api','/auth/me'],null)
      client.removeQueries({predicate:q=>q.queryKey[1]!=='/auth/me'})
    }
    window.addEventListener('utaia:expired',session)
    return()=>window.removeEventListener('utaia:expired',session)
  },[client])
  if(user.isPending) return <div className="initial"><Brand/><Loading/></div>
  return <Auth.Provider value={user.data??null}><Routes>
    <Route path="/" element={user.data?<Navigate to={user.data.role==='Administrador'?'/admin':'/inicio'} replace/>:<Welcome/>}/>
    <Route path="/login" element={<Login/>}/>
    <Route element={user.data?<Shell/>:<Navigate to="/login" replace/>}>
      <Route path="/inicio" element={<Dashboard/>}/>
      <Route path="/cursos" element={<Courses/>}/>
      <Route path="/cursos/:id" element={<CourseFromPath/>}/>
      <Route path="/cursos/:id/estudiantes/:student" element={<StudentProfile/>}/>
      {Object.entries({alertas:'alertas', 'alertas/reglas':'alertas', analisis:'analitica', agente:'asistente',
        recomendaciones:'recomendaciones', informes:'informes'}).map(([route,destination])=>
        <Route key={route} path={'/cursos/:id/'+route} element={<CourseFromPath destination={destination} rules={route==='alertas/reglas'}/>}/>)}
      <Route path="/estudiantes" element={<Students/>}/>
      <Route path="/calificaciones" element={<Grades/>}/>
      <Route path="/actividades" element={<Activities/>}/>
      <Route path="/analitica" element={<GroupAnalysis/>}/>
      <Route path="/alertas" element={<Alerts/>}/>
      <Route path="/asistente" element={<Assistant/>}/>
      <Route path="/recomendaciones" element={<Recommendations/>}/>
      <Route path="/informes" element={<Reports/>}/>
      <Route path="/notificaciones" element={user.data?.role==='Docente'?<Notifications/>:<Navigate to="/inicio" replace/>}/>
      <Route path="/perfil" element={<ProfileSettings/>}/>
      <Route path="/ayuda" element={<Help/>}/>
      {user.data&&<>
        <Route path="/admin" element={permission(<AdminHome/>,user.data)}/>
        <Route path="/usuarios" element={permission(<UsersAdmin/>,user.data)}/>
        <Route path="/moodle" element={permission(<MoodleConfig/>,user.data)}/>
        <Route path="/sincronizacion" element={permission(<SyncHistory/>,user.data)}/>
        <Route path="/auditoria" element={permission(<Audit/>,user.data)}/>
        <Route path="/correo" element={permission(<SmtpAdmin/>,user.data)}/>
      </>}
      <Route path="*" element={<Empty title="Página no disponible" action={<Link className="button" to="/inicio">Volver al panel</Link>}/>}/>
    </Route>
  </Routes></Auth.Provider>
}
function CourseFromPath({destination='inicio',rules=false}:{destination?:string;rules?:boolean}) {
  const {id}=useParams()
  return <Navigate replace to={'/'+destination+params({curso:Number(id),reglas:rules||undefined})}/>
}
function Shell() {
  const client=useQueryClient(), navigate=useNavigate(), user=useUser(), location=useLocation()
  const [collapsed,setCollapsed]=useState(false), [mobile,setMobile]=useState(false)
  const [search,setSearch]=useState(''),[showSearch,setShowSearch]=useState(false)
  const [drop,setDrop]=useState<'notifications'|'profile'|null>(null)
  const top=location.pathname.split('/')[1]
  const { course }=useCourse()
  const notifications=useApi<Page<Alert>>(drop==='notifications'&&course?'/cursos/'+course.id+'/alertas?state=Vigente&size=4':undefined)
  const result=useApi<{courses:Course[];students:{id:number;courseId:number;name:string}[]}>(search.trim().length>=2?'/buscar'+params({q:search.trim().slice(0,120)}):undefined)
  useEffect(()=>{setMobile(false);setDrop(null);setSearch('');setShowSearch(false)},[location.pathname])
  const go=async()=>{try{await write('/auth/logout','POST')}finally{
    client.setQueryData(['api','/auth/me'],null)
    client.removeQueries({predicate:q=>q.queryKey[1]!=='/auth/me'})
    navigate('/login')
  }}
  function links(items:typeof mainLinks|typeof supportLinks|typeof adminLinks) {
    return items.map(([page,Icon])=><NavLink className={({isActive})=>'nav-item '+(isActive?'selected':'')} key={page}
      title={collapsed?headName[page]:undefined} to={coursePath(page,course?.id)}><Icon size={18}/><span>{headName[page]}</span></NavLink>)
  }
  return <div className={'app-shell '+(collapsed?'collapsed ':'')+(user.settings?.density==='compacta'?'dense':'')}>
    <a href="#content" className="skip">Saltar al contenido</a>
    {mobile&&<button className="mobile-backdrop" aria-label="Cerrar navegación" onClick={()=>setMobile(false)}/>}
    <aside className={'sidebar '+(mobile?'is-open':'')}>
      <div className="side-brand"><Brand compact={collapsed}/><button className="icon-button collapse-button" aria-label={collapsed?'Expandir menú':'Contraer menú'} onClick={()=>setCollapsed(!collapsed)}>
        <PanelLeftClose size={17}/></button><button className="icon-button mobile-dismiss" aria-label="Cerrar menú" onClick={()=>setMobile(false)}><X size={18}/></button></div>
      <div className="workspace"><span className="workspace-icon"><GraduationCap size={19}/></span><div><strong>Universidad Técnica</strong><small>Espacio {user.role==='Administrador'?'administrativo':'docente'}</small></div></div>
      <nav aria-label="Navegación principal">
        <p className="nav-label">GENERAL</p>{links(mainLinks)}
        <p className="nav-label">APOYO DOCENTE</p>
        <NavLink className={({isActive})=>'nav-item assistant-nav '+(isActive?'selected':'')} to={coursePath('asistente',course?.id)} title="UTAIA Assistant"><Sparkles size={18}/><span>UTAIA Assistant</span></NavLink>
        {links(supportLinks)}
        {user.role==='Docente'&&<NavLink className={({isActive})=>'nav-item '+(isActive?'selected':'')} to={coursePath('notificaciones',course?.id)}>
          <Mail size={18}/><span>Notificaciones</span></NavLink>}
        {user.role==='Administrador'&&<><p className="nav-label">ADMINISTRACIÓN</p>{links(adminLinks)}</>}
      </nav>
      <div className="side-bottom"><NavLink className="nav-item" to="/ayuda"><CircleHelp size={18}/><span>Ayuda y recursos</span></NavLink>
        <div className="side-foot"><span className="side-foot-line"/><span>Universidad Técnica de Ambato</span></div></div>
    </aside>
    <div className="surface">
      <header className="topbar">
        <div className="breadcrumbs"><button className="icon-button mobile-nav" aria-label="Abrir menú" onClick={()=>setMobile(true)}><Menu size={22}/></button>
          <span>{user.role==='Administrador'?'Administración':'Espacio docente'}</span><span className="slash">/</span><strong>{headName[top]||'UTAIA'}</strong></div>
        <div className="top-tools">
          <div className={'global-search '+(showSearch?'search-open':'')} onBlur={e=>{if(!e.currentTarget.contains(e.relatedTarget))setShowSearch(false)}}>
            <Search size={17}/><input aria-label="Buscar cursos y estudiantes" placeholder="Buscar en UTAIA" value={search} onFocus={()=>setShowSearch(true)}
              onChange={e=>{setSearch(e.target.value);setShowSearch(true)}} onKeyDown={e=>{if(e.key==='Escape'){setShowSearch(false);e.currentTarget.blur()}}}/>
            {search&&<button className="plain icon-close" aria-label="Limpiar búsqueda" onClick={()=>setSearch('')}><X size={14}/></button>}
            {showSearch&&search.trim().length>=2&&<div className="popover search-results">
              {result.isFetching?<Loading/>:result.isError?<ErrorBox error={result.error}/>:<>
                {result.data?.courses.map(c=><Link key={'c'+c.id} to={coursePath('inicio',c.id)} onClick={()=>setShowSearch(false)}><BookOpen size={15}/>{c.name}</Link>)}
                {result.data?.students.map(s=><Link key={s.courseId+':'+s.id} to={'/cursos/'+s.courseId+'/estudiantes/'+s.id} onClick={()=>setShowSearch(false)}><Users size={15}/>{s.name}</Link>)}
                {!result.data?.courses.length&&!result.data?.students.length&&<span>Sin coincidencias.</span>}</>}
            </div>}
          </div>
          <div className="top-control"><button className="icon-button notif-button" aria-label="Notificaciones" aria-expanded={drop==='notifications'}
             onClick={()=>setDrop(drop==='notifications'?null:'notifications')}><Bell size={19}/></button>
            {drop==='notifications'&&<div className="popover notifications"><h3>Alertas vigentes</h3>
              {notifications.isFetching?<Loading/>:notifications.data?.items.length?notifications.data.items.map(a=><Link key={a.id} to={coursePath('alertas',course?.id)}><Bell size={15}/><span>{a.rule}<small>{a.student}</small></span></Link>):<span>Sin alertas vigentes.</span>}
              {user.role==='Docente'&&<Link to={coursePath('notificaciones',course?.id)}><Mail size={15}/>Centro de notificaciones</Link>}</div>}</div>
          <div className="top-control"><button className="profile-button" aria-label="Menú de cuenta" aria-expanded={drop==='profile'} onClick={()=>setDrop(drop==='profile'?null:'profile')}><Avatar name={user.name}/>
            <span className="profile-label"><strong>{user.name}</strong><small>{user.role}</small></span><ChevronDown size={14}/></button>
            {drop==='profile'&&<div className="popover profile-menu"><Link to="/perfil"><Settings2 size={15}/>Mi perfil</Link><button onClick={go}><LogOut size={15}/>Cerrar sesión</button></div>}</div>
        </div>
      </header>
      <main id="content" className={'main '+(top==='asistente'?'main-chat':'')} tabIndex={-1}><Outlet/></main>
    </div>
  </div>
}

function Welcome() {
  const { data }=useApi<{demo:boolean}>('/health')
  return <div className="public-page"><header><Brand/><Link className="button secondary" to="/login">Iniciar sesión</Link></header>
    <main className="welcome"><div className="welcome-copy"><span className="public-label"><GraduationCap size={17}/> Universidad Técnica de Ambato</span>
      <h1>Transformando datos en oportunidades de aprendizaje<span>.</span></h1>
      <p>Visualiza el progreso de tus cursos, identifica actividades que necesitan refuerzo y consulta a UTAIA Assistant con datos académicos verificables.</p>
      <Link className="button primary" to="/login">Ingresar a UTAIA <ArrowRight size={17}/></Link>
      {data?.demo&&<p className="public-demo">Demostración académica con datos ficticios.</p>}</div>
      <div className="welcome-art" aria-hidden="true"><div className="orbit o1"/><div className="orbit o2"/><div className="orbit o3"/>
      <div className="art-card art-card-a"><ChartNoAxesCombined size={24}/><span/><span/><span/></div><div className="art-card art-card-b"><Sparkles size={35}/></div>
      <div className="art-orb"><Activity size={54}/></div><span className="art-pulse"/></div></main>
  </div>
}
const schema=z.object({email:z.email('Introduce un correo válido.'),password:z.string().min(1,'Introduce tu contraseña.').max(128)})
type LoginForm=z.infer<typeof schema>
function Login() {
  const { data }=useApi<{demo:boolean}>('/health')
  const client=useQueryClient(), navigate=useNavigate()
  const existing=useContext(Auth)
  const [busy,setBusy]=useState(false), [failure,setFailure]=useState<unknown>()
  const { register,handleSubmit,setError,formState:{errors} }=useForm<LoginForm>()
  async function enter(demo:boolean,form?:LoginForm) {
    setFailure(undefined);setBusy(true)
    try {
      const payload=await write<{user:AuthUser}>(demo?'/auth/demo':'/auth/login','POST',form)
      client.removeQueries({predicate:q=>q.queryKey[1]!=='/auth/me'})
      client.setQueryData(['api','/auth/me'],payload.user)
      navigate(payload.user.role==='Administrador'?'/admin':demo?'/inicio':'/cursos',{replace:true})
    } catch(e){setFailure(e)} finally{setBusy(false)}
  }
  const submit=handleSubmit(values=>{
    const input=schema.safeParse(values)
    if(!input.success){for(const issue of input.error.issues)setError(issue.path[0] as keyof LoginForm,{message:issue.message});return}
    return enter(false,input.data)
  })
  if(existing&&!busy)return <Navigate to={existing.role==='Administrador'?'/admin':'/cursos'} replace/>
  return <div className="public-page login-page"><header><Brand/><Link className="button secondary" to="/">Inicio</Link></header>
    <main className="login-layout"><div className="login-art"><div className="orbit o1"/><div className="orbit o2"/><div className="orbit o3"/>
      <span className="public-label"><GraduationCap size={17}/> Universidad Técnica de Ambato</span><h2>Tu espacio de<br/>analítica académica.</h2>
      <p>Seguimiento, evidencia y asistencia docente.</p><span className="login-spark"><Sparkles size={82}/></span></div>
      <div className="login-box"><Heading title="Iniciar sesión" description="Usa tu cuenta de UTAIA para acceder a tus cursos."/>
        <form onSubmit={submit} noValidate className="form">
          <label>Correo electrónico<input type="email" autoComplete="username" placeholder="nombre@ejemplo.edu" {...register('email')}/>{errors.email&&<small>{errors.email.message}</small>}</label>
          <label>Contraseña<input type="password" autoComplete="current-password" placeholder="Tu contraseña" {...register('password')}/>{errors.password&&<small>{errors.password.message}</small>}</label>
          {failure!==undefined&&<ErrorBox error={failure}/>}
          <button className="button primary" type="submit" disabled={busy}>{busy?<Busy>Ingresando</Busy>:<>Ingresar <ArrowRight size={17}/></>}</button>
        </form>
        {data?.demo&&<div className="login-demo"><Tag tone="gold">Demostración local</Tag><button className="button secondary" disabled={busy} onClick={()=>enter(true)}>Explorar como docente</button></div>}
      </div></main>
  </div>
}
