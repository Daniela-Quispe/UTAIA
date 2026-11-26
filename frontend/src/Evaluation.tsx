import { useEffect, useState } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import { RefreshCw, TrendingUp } from 'lucide-react'
import { Bar, BarChart, CartesianGrid, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts'
import { date, num, useApi, write } from './api'
import { Card, Empty, ErrorBox, Source, Table, Tag, statusTone } from './ui'
import type { Course, EvaluationBook, EvaluationScore, SyncRun } from './types'

export function MoodleSync({course}: {course?: Pick<Course,'id'|'demo'|'synced'>}) {
  const client=useQueryClient()
  const [run,setRun]=useState<SyncRun>()
  const [starting,setStarting]=useState(false)
  const [failure,setFailure]=useState<unknown>()
  useEffect(()=>{
    if(!run || run.finished || !course) return
    const timer=setTimeout(async()=>{
      try{
        const result=await write<SyncRun>(`/cursos/${course.id}/sincronizaciones/${run.id}`,'GET')
        setRun(result)
        if(result.finished) await client.invalidateQueries({queryKey:['api']})
      }catch(error){setFailure(error);setRun(undefined)}
    },1400)
    return ()=>clearTimeout(timer)
  },[run,course?.id,client])
  async function start(){
    if(!course||starting||run&&!run.finished)return
    setStarting(true);setFailure(undefined)
    try {setRun(await write<SyncRun>(`/cursos/${course.id}/sincronizar`,'POST'))}
    catch(error){setFailure(error)}
    finally{setStarting(false)}
  }
  if(!course||course.demo)return null
  const busy=starting||!!run&&!run.finished
  return <div className="moodle-sync"><button className="button secondary" disabled={busy} onClick={()=>void start()}>
    <RefreshCw size={15} className={busy?'sync-spin':undefined}/>{busy?'Sincronizando…':'Sincronizar con Moodle'}
  </button>{failure!==undefined?<ErrorBox error={failure}/>:<div role="status" className="moodle-sync-note">
    {run?.finished?<><strong>{run.stage==='Finalizada'?run.status:run.stage}</strong>
      <span>{run.created} cursos nuevos · {run.updated} cursos actualizados · {run.students} estudiantes · {run.grades} calificaciones revisadas</span>
      {run.errors.length>0&&<span>{run.errors[0]}</span>}<span>{date(run.finished,true)}</span></>:
      run?<span>{run.stage}</span>:course.synced?<span>Última sincronización · {date(course.synced,true)}</span>:null}
  </div>}</div>
}

export const gradePoint=(value:number|null|undefined,max=10)=>value==null?'Pendiente':num(value,2)+' / '+num(max, max%1===0?0:2)

export function PartialBreakdown({score}: {score:EvaluationScore}) {
  return <div className="evaluation-parts">
    <div className="evaluation-final"><TrendingUp size={18}/><div><small>Nota final</small><strong>{gradePoint(score.final)}</strong></div></div>
    {score.parts.map(part=><details key={part.number} className="evaluation-part" open>
      <summary><span>{part.name}</span><strong>{gradePoint(part.score,part.max??10)}</strong></summary>
      {!part.complete&&<small className="muted">Subtotal registrado {num(part.subtotal,2)}. El parcial se calcula al completar sus componentes.</small>}
      {part.components.map(component=><details className="evaluation-component" key={component.code}>
        <summary><span>{component.name}</span><small>{component.graded}/{component.expected} notas</small><strong>{gradePoint(component.score,component.max??0)}</strong></summary>
        {component.items.length?<Table head={['Actividad','Nota original de Moodle','Ponderación','Aporte máximo','Aporte obtenido','Estado']}>
          {component.items.map(item=><tr key={item.id}><td>{item.moodleLink?<a href={item.moodleLink} target="_blank" rel="noreferrer">{item.name}</a>:item.name}</td>
            <td>{item.max==null?(item.grade==null?'Pendiente':num(item.grade,2)):gradePoint(item.grade,item.max)}</td>
            <td>{item.weightPercent==null?'Sin dato':<>{num(item.weightPercent,2)} % <small>del componente</small></>}</td>
            <td>{num(item.contribution,2)}</td>
            <td>{num(item.points,2)}</td><td><Tag tone={statusTone(item.state)}>{item.state}</Tag></td></tr>)}</Table>:
          <Empty title="Sin actividades para este filtro"/>}
      </details>)}
    </details>)}
  </div>
}

export function EvaluationSummary({course}: {course?:Course}) {
  const book=useApi<EvaluationBook>(course&&!course.demo?`/cursos/${course.id}/evaluacion`:undefined)
  if(!book.data?.structured)return null
  const values=book.data.group
  const series=[{label:'Primer parcial',value:values.first},{label:'Segundo parcial',value:values.second},{label:'Nota final',value:values.final}]
  return <Card title="Evaluación por parciales" description="Promedios sobre 10 de estudiantes con calificación completa">
    <div className="evaluation-summary">{series.map(item=><div key={item.label}><span>{item.label}</span><strong>{gradePoint(item.value)}</strong></div>)}</div>
    {series.some(item=>item.value!=null)&&<div className="evaluation-chart"><ResponsiveContainer width="100%" height={164}>
      <BarChart data={series}><CartesianGrid strokeDasharray="4 4" vertical={false}/><XAxis dataKey="label"/><YAxis domain={[0,10]}/>
        <Tooltip/><Bar dataKey="value" name="Promedio" fill="#ac2626" radius={[5,5,0,0]}/></BarChart>
    </ResponsiveContainer></div>}
    {!!values.components?.length&&<details className="evaluation-part"><summary><strong>Rendimiento por componente</strong></summary>
      <div className="evaluation-chart"><ResponsiveContainer width="100%" height={160}>
        <BarChart data={values.components.map(row=>({...row,label:row.part+'P '+row.code}))}>
          <CartesianGrid strokeDasharray="4 4" vertical={false}/><XAxis dataKey="label"/><YAxis domain={[0,4]}/>
          <Tooltip/><Bar dataKey="max" name="Máximo" fill="#e4bd5a"/><Bar dataKey="average" name="Promedio" fill="#ac2626"/>
        </BarChart>
      </ResponsiveContainer></div>
      <Table head={['Parcial','Componente','Promedio / Máximo','Estudiantes con datos']}>{values.components.map(row=><tr key={row.part+row.code}>
        <td>{row.part===1?'Primer parcial':'Segundo parcial'}</td><td>{row.code}</td><td>{gradePoint(row.average,row.max??0)}</td><td>{row.count}</td></tr>)}</Table>
    </details>}<Source data={book.data.data}/>
  </Card>
}
