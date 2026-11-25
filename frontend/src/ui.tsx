import { type ReactNode, useEffect, useId, useRef, useState } from 'react'
import { Link } from 'react-router-dom'
import { AlertCircle, ChevronLeft, ChevronRight, Clock3, Database, FileSearch, LoaderCircle, X } from 'lucide-react'
import { date, err, initials } from './api'
import type { Notice } from './types'

export function Brand({compact=false}: {compact?:boolean}) {
  return <Link to="/" aria-label="UTAIA, inicio" className="brand"><span className="brand-mark" aria-hidden="true"><i/><b/><em/></span>
    {!compact&&<span className="brand-words">UTAIA<small>ANALÍTICA ACADÉMICA</small></span>}</Link>
}
export function Avatar({name,src,large=false}: {name:string;src?:string;large?:boolean}) {
  const [broken,setBroken]=useState(false)
  useEffect(()=>setBroken(false),[src])
  const hue=(name.charCodeAt(0)+name.length)%5
  return <span className={'avatar avatar-'+hue+(large?' avatar-large':'')} aria-hidden="true">
    {src&&!broken ? <img src={src} alt="" loading="lazy" onError={()=>setBroken(true)} /> : initials(name)}</span>
}
export function Heading({title,description,actions}: {title:string;description?:string;actions?:ReactNode}) {
  return <header className="page-head"><div><h1>{title}</h1>{description&&<p>{description}</p>}</div>{actions&&<div className="page-actions">{actions}</div>}</header>
}
export function Card({title,description,actions,children,className=''}: {title?:string;description?:string;actions?:ReactNode;children:ReactNode;className?:string}) {
  return <section className={'card '+className}>{(title||actions)&&<header className="card-head"><div>{title&&<h2>{title}</h2>}{description&&<p>{description}</p>}</div>{actions}</header>}{children}</section>
}
export function Empty({title='Sin resultados',message='Prueba con otra búsqueda o cambia los filtros.',action}: {title?:string;message?:string;action?:ReactNode}) {
  return <div className="empty"><span className="empty-icon"><FileSearch size={23}/></span><h3>{title}</h3><p>{message}</p>{action}</div>
}
export function Loading() { return <div className="skeleton" role="status" aria-label="Cargando"><i/><i/><i/></div> }
export function ErrorBox({error}: {error:unknown}) { return <div className="feedback error" role="alert"><AlertCircle size={17}/>{err(error)}</div> }
export function Feedback({children}: {children:ReactNode}) { return <div className="feedback" role="status">{children}</div> }
export function Source({data}: {data:Notice}) {
  return <><div className="source"><span><Database size={14}/> {data.source}</span><span><Clock3 size={14}/> {date(data.synced,true)}</span></div>
    {(data.partial||data.stale)&&<details className="past"><summary>{data.partial?'Datos incompletos':'Datos desactualizados'}</summary>
      <p>{data.warnings.length?data.warnings.join(' '):'Revisa la última sincronización antes de interpretar los indicadores.'}</p></details>}</>
}
export function Tag({children,tone}: {children:ReactNode;tone?:'red'|'green'|'gold'|'gray'}) {
  return <span className={'tag '+(tone||'gray')}>{children}</span>
}
export function statusTone(value:string): 'red'|'green'|'gold'|'gray' {
  if(['Vigente','Fallida','Denegado','Error','Sin entrega','Sin conexión'].includes(value)) return 'red'
  if(['Activa','Completada','Aceptada','Correcto','Conectado','Exitosa','Disponible'].includes(value)) return 'green'
  if(['Por verificar','En curso','Pendiente','Pendiente de calificar','Con errores','Propuesta'].includes(value)) return 'gold'
  return 'gray'
}
export function Pager({page,size,total,set}: {page:number;size:number;total:number;set:(n:number)=>void}) {
  const max=Math.max(1,Math.ceil(total/size))
  return <footer className="pager"><span>{total===0?'0 resultados':(<>{(page-1)*size+1}–{Math.min(page*size,total)} de {total}</>)}</span><div><button className="icon-button" aria-label="Página anterior" disabled={page<=1} onClick={()=>set(page-1)}><ChevronLeft size={17}/></button><span>{page} / {max}</span><button className="icon-button" aria-label="Página siguiente" disabled={page>=max} onClick={()=>set(page+1)}><ChevronRight size={17}/></button></div></footer>
}
export function Table({head,children}: {head:string[];children:ReactNode}) {
  return <div className="table-scroll"><table><thead><tr>{head.map(h=><th key={h} scope="col">{h}</th>)}</tr></thead><tbody>{children}</tbody></table></div>
}
export function Busy({children}: {children:ReactNode}) { return <><LoaderCircle className="spin" size={16}/>{children}</> }
export function Dialog({title,close,children}: {title:string;close:()=>void;children:ReactNode}) {
  const ref=useRef<HTMLDialogElement>(null), titleId=useId()
  useEffect(()=>{const dialog=ref.current;dialog?.showModal();return()=>dialog?.close()},[])
  return <dialog ref={ref} aria-labelledby={titleId} onCancel={event=>{event.preventDefault();close()}} className="dialog">
    <header><h2 id={titleId}>{title}</h2><button className="icon-button" aria-label="Cerrar" onClick={close}><X size={20}/></button></header>
    <div>{children}</div></dialog>
}
