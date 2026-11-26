const fs = require('node:fs')
const path = require('node:path')
const assert = require('node:assert/strict')
const {createHash} = require('node:crypto')
const {execFileSync} = require('node:child_process')

const root = path.resolve(__dirname, '..')
process.env.PLAYWRIGHT_BROWSERS_PATH ??= path.join(root, '.runtime/browsers')
const {chromium} = require(path.join(root, 'frontend/node_modules/playwright'))
const origin = 'http://127.0.0.1:5189'
const local = name => path.join(root, '.runtime', name)
const output = local('pedagogia-ui')
const resume = process.argv.includes('--continuar')
const onlyAriel = process.argv.includes('--solo-ariel')
fs.mkdirSync(output, {recursive:true})

async function api(page, route) {
  const result = await page.request.get(origin+'/api'+route)
  assert.ok(result.ok(), route+' HTTP '+result.status())
  return result.json()
}

async function submit(page, suffix, trigger, method='POST') {
  const response = page.waitForResponse(r=>r.url().endsWith(suffix)&&r.request().method()===method, {timeout:505000})
  await trigger()
  const result = await response
  assert.ok(result.ok(), String(result.status())+' '+(await result.text()).slice(0,500))
  return result.json()
}

async function sync(page, courseId) {
  await page.goto(origin+'/calificaciones?curso='+courseId)
  const job = await submit(page, '/sincronizar', ()=>page.getByRole('button',{name:'Sincronizar con Moodle',exact:true}).click())
  for(let i=0;i<100;i++) {
    const state=await api(page,'/cursos/'+courseId+'/sincronizaciones/'+job.id)
    if(state.finished){assert.equal(state.status,'Exitosa',JSON.stringify(state.errors));return state}
    await new Promise(resolve=>setTimeout(resolve,500))
  }
  throw new Error('La sincronización no terminó.')
}

function grounding(result, profile, source, days) {
  const {text,evidence,generation,model} = result.document.proposal
  assert.equal(result.document.student, profile.student.name)
  assert.equal(generation, 'qwen3')
  assert.match(model, /^qwen3/)
  assert.match(text.diagnosis,new RegExp(profile.student.name,'u'))
  const official=new Map(profile.activities.map(a=>['A'+a.id,a]))
  const refs=new Map(evidence.map(e=>[e.id,e]))
  const signals=new Map(source.activities.map(a=>[a.id,a]))
  const phrases=/evidencia disponible|error verificable|presentar una evidencia de avance|falta de compromiso/i
  for(const e of evidence.filter(e=>e.id.startsWith('A'))) {
    const original=official.get(e.id)
    const signal=signals.get(e.id)
    assert.ok(original&&signal)
    assert.equal(e.grade,original.grade)
    assert.equal(e.activity,original.name)
    assert.equal(e.url,original.moodleLink)
    assert.equal(e.feedback,signal.feedback)
    assert.equal(e.rubric,signal.rubric)
    assert.equal(e.points,signal.points)
  }
  assert.deepEqual(text.recommendations.map(r=>r.evidence[0]),source.focus.length?source.focus.map(e=>e.id):
    [source.strengths[0]?.id??source.reference.id])
  for(const r of text.recommendations){
    const detail=r.intervention
    for(const key of ['title','context','problem','why','strategy','teacher','expected','priorityReason'])
      assert.ok(detail[key]?.length>=10,key)
    assert.equal(detail.studentSteps.length,3)
    assert.ok(new Set(detail.studentSteps).size===3)
    assert.ok(detail.resources.length||detail.resourceSuggestion)
    assert.ok(detail.teacher.split(/\s+/u).length>=6,'La acción docente tiene que ser concreta')
    assert.doesNotMatch(detail.resourceSuggestion??'',/\b(?:oficial(?:es)?|autorizad[oa]s?|publicad[oa]s?|moodle)\b/i)
    assert.ok(r.evidence.every(id=>refs.has(id)))
    assert.equal(detail.priority,refs.get(r.evidence[0]).priority??'Baja')
    assert.doesNotMatch(JSON.stringify(r),phrases)
    if(refs.get(r.evidence[0]).normalized===0)assert.match(detail.problem,/0,00\/10/)
    if(/^Examen \d+$/.test(r.activity)&&!refs.get(r.evidence[0]).rubric&&!refs.get(r.evidence[0]).feedback){
      assert.ok(detail.coverageOnly)
      assert.match(detail.studentSteps[1],/Solicita al docente/)
    }
    if(source.summary.first==null||source.summary.second==null)
      assert.doesNotMatch(detail.priorityReason,/dos parciales completos/)
  }
  assert.equal(text.schedule.length,days)
  for(const [i,day] of text.schedule.entries()){
    assert.equal(day.day,i+1)
    assert.equal(day.minutes,result.document.proposal.options.minutes)
    assert.ok(day.session.topic&&day.session.instructions&&day.session.product&&day.session.teacher&&day.check)
    assert.ok(day.evidence.every(id=>refs.has(id)))
  }
  for(let i=1;i<days;i++)assert.notEqual(text.schedule[i].session.instructions,text.schedule[i-1].session.instructions)
  return {student:profile.student.name,priorities:text.recommendations.map(r=>({
    activity:r.activity,title:r.intervention.title,note:refs.get(r.evidence[0]).normalized,
    reason:r.intervention.priorityReason,why:r.intervention.why,steps:r.intervention.studentSteps})),
    missing:text.limitation??null,days,model}
}

function readPdf(file) {
  return JSON.parse(execFileSync('python',['-c',
    'import sys,json; from pypdf import PdfReader; print(json.dumps([p.extract_text() for p in PdfReader(sys.argv[1]).pages],ensure_ascii=False))',
    file],{encoding:'utf8',env:{...process.env,PYTHONIOENCODING:'utf-8'}}))
}
async function renderPdf(page, dialog, file, rec, days, reuse=false) {
  if(!reuse||!fs.existsSync(file)){
    const download=page.waitForEvent('download')
    await dialog.getByRole('link',{name:'Descargar PDF',exact:true}).click()
    await (await download).saveAs(file)
  }
  const pdf=readPdf(file)
  assert.ok(pdf.every((p,i)=>p.includes('Página '+(i+1))&&p.includes('UNIVERSIDAD TÉCNICA DE AMBATO')))
  const full=pdf.join(' ').replace(/\s+/g,' ')
  for(const label of [rec.intervention.title,'Por qué se recomienda','Justificación de la prioridad','Acciones del estudiante',
    'Recursos de aprendizaje','Indicador de seguimiento','Evidencias y recursos de Moodle',
    'Evidencia a presentar','Seguimiento docente','Criterio de evaluación','Día '+days])assert.ok(full.includes(label),label)
  return pdf
}

async function reviewAssistantPlan(page, courseId, roster, result) {
  const student=roster.find(s=>s.name==='Ariel Soto')
  const threads=await api(page,'/agente/conversaciones')
  let plan
  for(const thread of threads.filter(t=>t.courseId===courseId&&t.title.startsWith('Genera un plan de estudio para Ariel Soto'))){
    const conversation=await api(page,'/agente/conversaciones/'+thread.id)
    for(const message of conversation.messages){
      const link=message.response.savedPlans?.find(x=>x.studentId===student.id)
      if(!link)continue
      const candidate=await api(page,'/planes/'+link.id)
      if(!candidate.summary.superseded&&candidate.document.proposal.text.recommendations.some(r=>r.intervention?.coverageOnly)){
        plan=candidate
        break
      }
    }
    if(plan)break
  }
  assert.ok(plan?.summary.state==='Pendiente de revisión','Falta el plan pendiente generado desde UTAIA Assistant.')
  const url=origin+'/recomendaciones?curso='+courseId+'&estudiante='+student.id+'&plan='
  const dialog=page.getByRole('dialog')
  const send=async (row,confirmed)=>page.request.post(origin+'/api/planes/'+row.summary.id+'/envio',
    {data:{revision:row.summary.revision,confirmed}})
  const edit=async (row,diagnosis)=>{
    await dialog.getByRole('button',{name:'Editar contenido',exact:true}).click()
    await dialog.getByLabel('Diagnóstico',{exact:true}).fill(diagnosis)
    const changed=await submit(page,'/planes/'+row.summary.id,
      ()=>dialog.getByRole('button',{name:'Guardar nueva versión'}).click(),'PATCH')
    assert.equal(changed.summary.version,row.summary.version+1)
    assert.equal(changed.summary.state,'Pendiente de revisión')
    assert.equal(changed.document.proposal.generation,'qwen3-edited')
    assert.equal(changed.document.proposal.text.diagnosis,diagnosis)
    assert.deepEqual(changed.document.proposal.evidence,row.document.proposal.evidence)
    await page.waitForURL(url+changed.summary.id)
    await dialog.getByText('Qwen3 · edición docente',{exact:true}).waitFor()
    return changed
  }
  await page.goto(url+plan.summary.id)
  const pending=await send(plan,true)
  assert.equal(pending.status(),409)
  const edit1=await edit(plan,plan.document.proposal.text.diagnosis+' Revisar el boceto inicial durante la tutoría.')
  await dialog.getByRole('button',{name:'Rechazar plan',exact:true}).click()
  const comment='Falta acordar el momento de verificación con el estudiante.'
  await dialog.getByLabel('Comentarios de revisión').fill(comment)
  const rejected=await submit(page,'/revision',()=>dialog.getByRole('button',{name:'Confirmar rechazo'}).click())
  assert.equal(rejected.summary.state,'Rechazado')
  assert.equal(rejected.comments,comment)
  assert.equal((await send(rejected,true)).status(),409)
  await dialog.getByText(comment,{exact:false}).waitFor()
  const edit2=await edit(rejected,plan.document.proposal.text.diagnosis+' Acordar la tutoría al revisar el primer avance.')
  await dialog.getByRole('button',{name:'Aprobar plan',exact:true}).click()
  const approved=await submit(page,'/revision',()=>dialog.getByRole('button',{name:'Aprobar sin enviar'}).click())
  assert.equal(approved.summary.state,'Aprobado')
  assert.equal(approved.attempts,0)
  assert.equal((await send(approved,false)).status(),400)
  const pdf=await renderPdf(page,dialog,path.join(output,'asistente-aprobado.pdf'),
    approved.document.proposal.text.recommendations[0],28)
  assert.ok(pdf.some(p=>p.includes('Acordar la tutoría al revisar el primer avance.')))
  const row=await api(page,'/planes/'+approved.summary.id)
  assert.equal(row.summary.state,'Aprobado')
  assert.equal(row.attempts,0)
  result.assistant={...result.assistant,edited:true,approved:true,rejected:true,pendingSend:409,
    rejectedSend:409,unconfirmedSend:400,approvedPdfPages:pdf.length,series:row.summary.seriesId}
}

async function reviewGroup(page,course,result) {
  const prefix='/cursos/'+course.id
  const data=await api(page,prefix+'/planes/evidencias?group=true')
  const ground=new Map(data.profiles[0].focus.map(e=>[e.activity,e]))
  const saved=(await api(page,prefix+'/recomendaciones?size=25')).items
  const group=Array.from(ground.keys(),activity=>saved.find(row=>row.activity===activity&&row.evidence.pedagogy))
  assert.equal(group.length,3)
  await page.goto(origin+'/recomendaciones?curso='+course.id)
  for(const row of group){
    assert.ok(row&&!row.studentId)
    const {pedagogy,references,value,graded}=row.evidence
    const detail=pedagogy.intervention
    const source=ground.get(row.activity)
    assert.equal(value,source.grade)
    assert.equal(graded,source.records)
    assert.equal(detail.priority,source.priority)
    assert.equal(detail.priorityReason,source.priorityReason)
    assert.ok(references.every(r=>!r.id.startsWith('S')&&!r.feedback))
    assert.ok(detail.why&&detail.problem&&detail.expected&&detail.studentSteps.length===3&&pedagogy.indicator)
    const card=page.locator('.recommendations-list .study-intervention').filter({hasText:detail.title}).first()
    await card.locator('summary').first().click()
    for(const name of ['Por qué se recomienda','Problema identificado','Objetivo de aprendizaje','Acompañamiento docente','Resultado esperado','Indicador de seguimiento']){
      assert.ok(await card.getByRole('heading',{name,exact:true}).isVisible(),name)
    }
  }
  assert.equal(new Set(group.map(r=>r.evidence.pedagogy.intervention.studentSteps[1])).size,group.length)
  result.group={count:group.length,aggregate:group[0].evidence.graded,hasStudentFeedback:false,
    verified:group.map(r=>({activity:r.activity,average:r.evidence.value,records:r.evidence.graded,
      title:r.evidence.pedagogy.intervention.title}))}
}

async function main(){
  const browser=await chromium.launch()
  const records=path.join(output,'resultados.json')
  const previous=fs.existsSync(records)?JSON.parse(fs.readFileSync(records,'utf8')):null
  const review=process.argv.includes('--revision-asistente')
  const persistence=process.argv.includes('--persistencia-final')
  const groups=process.argv.includes('--grupos-guardados')
  if(onlyAriel)assert.ok(previous?.group&&previous?.delivery,'Primero ejecuta el recorrido completo.')
  const result=review||persistence||groups?previous:onlyAriel?{...previous,students:previous.students.filter(s=>s.student!=='Ariel Soto')}:{students:[]}
  const save=()=>fs.writeFileSync(records,JSON.stringify(result,null,2)+'\n')
  try {
    const context=await browser.newContext({viewport:{width:1400,height:960},acceptDownloads:true})
    const page=await context.newPage()
    const errors=[]
    page.on('pageerror',e=>errors.push(e.message))
    await page.goto(origin+'/login')
    await page.getByLabel('Correo electrónico').fill('docente-lab@utaia.demo')
    await page.getByLabel('Contraseña').fill(fs.readFileSync(local('utaia-teacher.secret'),'utf8').trim())
    await Promise.all([page.waitForURL('**/cursos'),page.getByRole('button',{name:'Ingresar',exact:true}).click()])
    const course=(await api(page,'/cursos?size=100')).items.find(c=>c.code==='LAB-AGIL')
    const prefix='/cursos/'+course.id
    if(groups){
      assert.ok(result?.group?.count)
      await reviewGroup(page,course,result)
      assert.deepEqual(errors,[])
      save()
      console.log('APROBADO contenido, referencias y cobertura de las tres recomendaciones grupales')
      return
    }
    if(persistence){
      assert.ok(result?.assistant?.savedPlan&&result.delivery.simulated)
      const history=(await api(page,prefix+'/planes?size=100')).items
      let series=result.assistant.series
      if(!series){
        for(const row of history.filter(p=>p.student==='Ariel Soto'&&p.days===28&&p.version===3&&p.state==='Aprobado')){
          const review=await api(page,'/planes/'+row.id)
          if(review.document.proposal.text.diagnosis.includes('Acordar la tutoría al revisar el primer avance.')){
            series=row.seriesId
            break
          }
        }
      }
      assert.ok(series,'Falta la serie probada mediante revisión docente.')
      const versions=history.filter(row=>row.seriesId===series).sort((a,b)=>a.version-b.version)
      assert.deepEqual(versions.map(row=>row.state),['Pendiente de revisión','Rechazado','Aprobado'])
      const sent=history.find(row=>row.student==='Ana Luna'&&row.days===7&&row.state==='Enviado'&&!row.superseded)
      assert.ok(sent)
      const receipt=await api(page,'/planes/'+sent.id)
      assert.equal(receipt.attempts,1)
      assert.equal(receipt.mailbox.mode,'Simulado')
      await page.goto(origin+'/recomendaciones?curso='+course.id+'&estudiante='+sent.studentId+'&plan='+sent.id)
      await page.getByRole('dialog').getByText('Correo simulado',{exact:false}).waitFor()
      const approved=await api(page,'/planes/'+versions.at(-1).id)
      const rejected=await api(page,'/planes/'+versions[1].id)
      const original=await api(page,'/planes/'+versions[0].id)
      assert.equal(rejected.comments,'Falta acordar el momento de verificación con el estudiante.')
      assert.deepEqual(approved.document.proposal.evidence,original.document.proposal.evidence)
      const send=(row,confirmed)=>page.request.post(origin+'/api/planes/'+row.summary.id+'/envio',
        {data:{revision:row.summary.revision,confirmed}})
      const [pendingSend,rejectedSend,unconfirmedSend]=await Promise.all([send(original,true),send(rejected,true),send(approved,false)])
      assert.deepEqual([pendingSend.status(),rejectedSend.status(),unconfirmedSend.status()],[409,409,400])
      await page.goto(origin+'/recomendaciones?curso='+course.id+'&estudiante='+approved.summary.studentId+'&plan='+approved.summary.id)
      const approvedPdf=await renderPdf(page,page.getByRole('dialog'),path.join(output,'asistente-aprobado.pdf'),
        approved.document.proposal.text.recommendations[0],28)
      assert.ok(approvedPdf.some(p=>p.includes('Acordar la tutoría al revisar el primer avance.')))
      result.assistant={...result.assistant,series,edited:true,approved:true,rejected:true,
        pendingSend:409,rejectedSend:409,unconfirmedSend:400,approvedPdfPages:approvedPdf.length}
      result.persistence={verified:true,assistantVersions:versions.length,simulatedDeliveries:receipt.attempts}
      save()
      console.log('APROBADO persistencia de versiones, revisión y buzón tras reiniciar')
      return
    }
    if(review){
      assert.ok(result?.assistant?.savedPlan)
      const roster=(await api(page,prefix+'/estudiantes?size=100')).items
      await reviewAssistantPlan(page,course.id,roster,result)
      assert.deepEqual(errors,[])
      save()
      console.log('APROBADO revisión, edición, rechazo, aprobación y PDF de un plan de UTAIA Assistant')
      return
    }
    if(process.argv.includes('--sin-sincronizar')){
      assert.equal(previous?.synchronization.status,'Exitosa')
      result.synchronization=previous.synchronization
    }else{
      const syncRun=await sync(page,course.id)
      result.synchronization={status:syncRun.status,grades:syncRun.grades}
    }
    if(process.argv.includes('--sync-only')){save();return}
    const roster=(await api(page,prefix+'/estudiantes?size=100')).items
    const names=['Ana Luna','Sofía Naranjo','Ariel Soto']
    const dialog=page.getByRole('dialog')
    for(const [i,name] of names.entries()){
      if(onlyAriel&&i!==2)continue
      const days=[7,14,28][i]
      const student=roster.find(s=>s.name===name)
      const profile=await api(page,prefix+'/estudiantes/'+student.id+'/seguimiento')
      const source=(await api(page,prefix+'/planes/evidencias?students='+student.id)).profiles[0]
      let draft
      if(resume&&(i<2||process.argv.includes('--solo-exportar'))){
        const history=(await api(page,prefix+'/planes?studentId='+student.id+'&size=100')).items
        for(const version of history.filter(v=>v.kind==='plan'&&v.days===days&&(!v.superseded||i===2))){
          const saved=await api(page,'/planes/'+version.id)
          if(i===2&&(!saved.document.proposal.text.recommendations.some(r=>r.intervention?.coverageOnly)||
            saved.document.proposal.text.recommendations.some(r=>r.intervention?.priorityReason.includes('dos parciales completos'))))continue
          if(saved.document.proposal.generation==='qwen3'&&saved.document.proposal.text.recommendations.every(r=>
            r.intervention?.teacher?.split(/\s+/u).length>=6&&
            !/\b(?:oficial(?:es)?|autorizad[oa]s?|publicad[oa]s?|moodle)\b/i.test(r.intervention.resourceSuggestion??''))){
            draft=saved
            break
          }
        }
      }
      if(draft){
        await page.goto(origin+'/recomendaciones?curso='+course.id+'&estudiante='+student.id+'&plan='+draft.summary.id)
      }else if(i===2){
        await page.goto(origin+'/asistente?curso='+course.id)
        const question='Genera un plan de estudio para '+name+' durante cuatro semanas con 25 minutos diarios.'
        await page.getByRole('textbox',{name:'Pregunta para UTAIA Assistant'}).fill(question)
        await page.getByRole('button',{name:'Enviar pregunta'}).click()
        const exchange=page.locator('article.chat-exchange').filter({has:page.getByText(question,{exact:true})})
        const link=exchange.getByRole('link',{name:/Revisar plan.*Ariel Soto/})
        const failure=exchange.locator('.answer-main').filter({
          hasText:/Selecciona un estudiante matriculado|No encontré|Qwen3 no|Qwen3 superó|Qwen3 interrumpió|Qwen3 está atendiendo/})
        await Promise.race([link.waitFor({timeout:505000}),failure.waitFor({timeout:505000}).then(async()=>{
          throw new Error(await failure.first().textContent())
        })])
        const planId=new URL(await link.getAttribute('href'),origin).searchParams.get('plan')
        draft=await api(page,'/planes/'+planId)
        assert.equal(draft.document.proposal.options.minutes,25)
        await link.click()
        result.assistant={...result.assistant,streamedInInterface:true,savedPlan:true,days,minutes:25}
      }else{
        await page.goto(origin+'/recomendaciones?curso='+course.id+'&modalidad=individual')
        await page.getByRole('button',{name,exact:true}).click()
        await page.getByLabel('Duración',{exact:true}).selectOption(String(days))
        draft=await submit(page,prefix+'/planes',()=>page.getByRole('button',{name:'Generar plan de estudio personalizado'}).click())
      }
      result.students.push(grounding(draft,profile,source,days))
      await dialog.getByText('Contenido generado con Qwen3',{exact:true}).waitFor()
      assert.ok(await dialog.getByRole('heading',{name:'Por qué se recomienda',exact:true}).first().isVisible())
      const rec=draft.document.proposal.text.recommendations[0]
      await dialog.getByText('Evidencias de la intervención ('+rec.evidence.length+')',{exact:true}).first().click()
      assert.ok(await dialog.getByRole('link',{name:'Consultar registro en Moodle'}).first().isVisible())
      if(i===0){
        assert.equal(source.focus[0].activity,'Historias de usuario')
        assert.equal(source.focus[0].grade,0)
        assert.equal(source.focus[0].priority,'Alta')
        let approved=draft
        if(approved.summary.state==='Pendiente de revisión'){
          await dialog.getByRole('button',{name:'Aprobar plan',exact:true}).click()
          approved=await submit(page,'/revision',()=>dialog.getByRole('button',{name:'Aprobar sin enviar'}).click())
        }
        const file=path.join(output,'plan-aprobado.pdf')
        const pdf=await renderPdf(page,dialog,file,rec,days,approved.summary.state==='Enviado')
        result.pdfPages=pdf.length
        let sent=approved
        if(sent.summary.state==='Aprobado'){
          await dialog.getByRole('button',{name:'Enviar por correo',exact:true}).click()
          sent=await submit(page,'/envio',()=>dialog.getByRole('button',{name:'Confirmar envío simulado'}).click())
        }
        assert.equal(sent.summary.state,'Enviado')
        assert.ok(sent.summary.reviewed&&sent.mailbox?.mode==='Simulado')
        assert.equal(sent.attempts,1)
        const attachmentReply=await page.request.get(origin+'/api/planes/'+approved.summary.id+'/adjunto')
        assert.equal(attachmentReply.status(),200)
        const attachment=await attachmentReply.body()
        const attachmentFile=path.join(output,'adjunto-simulado.pdf')
        fs.writeFileSync(attachmentFile,attachment)
        assert.deepEqual(readPdf(attachmentFile),pdf)
        const replay=await page.request.post(origin+'/api/planes/'+approved.summary.id+'/envio',{
          data:{revision:approved.summary.revision,confirmed:true}})
        assert.equal(replay.status(),200)
        assert.equal((await replay.json()).attempts,1)
        const retained=await page.request.get(origin+'/api/planes/'+approved.summary.id+'/adjunto')
        const hash=data=>createHash('sha256').update(data).digest('hex')
        assert.equal(hash(await retained.body()),hash(attachment))
        result.delivery={approved:true,simulated:true,attempts:sent.attempts,sameApprovedContent:true,identicalOnReplay:true}
      }
      if(i===2){
        await dialog.getByText('Semana 4',{exact:false}).click()
        assert.ok(await dialog.getByText('Día 28',{exact:true}).isVisible())
        result.longPdfPages=(await renderPdf(page,dialog,path.join(output,'plan-cuatro-semanas.pdf'),rec,days)).length
        assert.match(readPdf(path.join(output,'plan-cuatro-semanas.pdf')).join(' '), /Aporte obtenido\s+pendiente/u)
        await page.setViewportSize({width:390,height:844})
        await dialog.getByText('Recomendaciones personalizadas',{exact:true}).scrollIntoViewIfNeeded()
        assert.ok(await dialog.evaluate(el=>el.scrollWidth<=el.clientWidth+1))
        await page.screenshot({path:path.join(output,'recomendacion-movil.png')})
        await page.setViewportSize({width:1400,height:960})
      }
      save()
      console.log('APROBADO '+name+' · '+days+' días · '+rec.intervention.title)
    }
    assert.equal(new Set(result.students.map(s=>s.priorities.map(r=>r.steps[0]).join(' | '))).size,3)
    if(onlyAriel){
      assert.deepEqual(errors,[])
      assert.ok(result.group.count>0&&result.delivery.attempts===1)
      return
    }
    await page.goto(origin+'/recomendaciones?curso='+course.id)
    const group=await submit(page,'/generar?pedagogica=true',()=>page.getByRole('button',{name:'Generar recomendaciones grupales'}).click())
    assert.ok(group.count>0)
    await reviewGroup(page,course,result)
    assert.deepEqual(errors,[])
    save()
    console.log('APROBADO alcance del curso, revisión, PDF y envío simulado')
  } finally {await browser.close()}
}

main().catch(error=>{console.error(error);process.exitCode=1})
