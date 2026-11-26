const fs=require('node:fs')
const path=require('node:path')
const assert=require('node:assert/strict')
const {execFileSync}=require('node:child_process')
const root=path.resolve(__dirname,'..')
process.env.PLAYWRIGHT_BROWSERS_PATH??=path.join(root,'.runtime/browsers')
const {chromium}=require(path.join(root,'frontend/node_modules/playwright'))
const origin='http://127.0.0.1:5189'
const privateFile=name=>fs.readFileSync(path.join(root,'.runtime',name),'utf8').trim()
const evidence=name=>path.join(root,'docs/evidencias',name)
const output=evidence('planes-ui.json')

async function api(page,route,expected=200,body,method='POST'){
  const request=body===undefined?await page.request.get(origin+'/api'+route,{timeout:110000}):
    await page.request.fetch(origin+'/api'+route,{method,data:body,timeout:125000})
  assert.equal(request.status(),expected,route+' · HTTP '+request.status()+(request.ok()?'':' · '+(await request.text()).slice(0,260)))
  return request.json()
}
async function login(page){
  await page.goto(origin+'/login')
  await page.getByLabel('Correo electrónico').fill('docente-lab@utaia.demo')
  await page.getByLabel('Contraseña').fill(privateFile('utaia-teacher.secret'))
  await Promise.all([page.waitForURL('**/cursos'),page.getByRole('button',{name:'Ingresar',exact:true}).click()])
}
async function sync(page,course){
  await page.goto(origin+'/calificaciones?curso='+course)
  const queued=page.waitForResponse(r=>r.url().endsWith('/cursos/'+course+'/sincronizar')&&r.request().method()==='POST')
  await page.getByRole('button',{name:'Sincronizar con Moodle',exact:true}).click()
  const response=await queued
  assert.equal(response.status(),202)
  const run=await response.json()
  for(let i=0;i<100;i++){
    const update=await api(page,'/cursos/'+course+'/sincronizaciones/'+run.id)
    if(update.finished){assert.equal(update.status,'Exitosa',JSON.stringify(update.errors));return update}
    await new Promise(r=>setTimeout(r,650))
  }
  throw new Error('La sincronización de Moodle no terminó')
}
async function savePdf(page,link,destination,requirements){
  const download=page.waitForEvent('download')
  await link.click()
  await (await download).saveAs(destination)
  const pages=JSON.parse(execFileSync('python',['-c',
    'import sys,json; from pypdf import PdfReader; print(json.dumps([p.extract_text() for p in PdfReader(sys.argv[1]).pages],ensure_ascii=False))',destination],
    {encoding:'utf8',env:{...process.env,PYTHONIOENCODING:'utf-8'}}))
  assert.ok(pages.every((p,i)=>p.includes('Página '+(i+1))&&p.includes('UNIVERSIDAD TÉCNICA DE AMBATO')&&p.length>180))
  for(const term of requirements)assert.ok(pages.join(' ').includes(term),'Falta '+term+' en el PDF')
  return pages.length
}
function verifyGrounding(plan,profile){
  assert.equal(plan.document.student,profile.student.name)
  const {text,evidence,options}=plan.document.proposal
  const sources=new Map(profile.activities.map(a=>['A'+a.id,a]))
  const references=new Map(evidence.map(e=>[e.id,e]))
  assert.ok(text.diagnosis.includes(profile.student.name))
  for(const item of evidence.filter(e=>e.id.startsWith('A'))){
    const actual=sources.get(item.id)
    assert.ok(actual)
    assert.equal(item.activity,actual.name)
    assert.equal(item.grade,actual.grade)
    if(item.url)assert.equal(item.url,actual.moodleLink)
  }
  for(const record of [...text.recommendations,...text.schedule]){
    assert.ok(record.evidence.length>0)
    assert.ok(record.evidence.every(id=>references.has(id)))
    assert.ok(record.evidence.some(id=>record.activity.includes(references.get(id).activity)||id.startsWith('S')))
  }
  assert.equal(text.schedule.length,options.kind==='plan'?options.days:0)
  return {references:evidence.length,topics:text.topics,modelApplied:plan.document.proposal.modelApplied}
}
async function next(page,match,trigger){
  const waiting=page.waitForResponse(r=>r.request().method()!=='GET'&&match(r),{timeout:125000})
  await trigger()
  const response=await waiting
  assert.ok(response.ok(),'HTTP '+response.status()+' '+(await response.text()).slice(0,330))
  return response.json()
}

async function main(){
  const browser=await chromium.launch()
  try{
    const context=await browser.newContext({viewport:{width:1440,height:940},acceptDownloads:true})
    const page=await context.newPage()
    const errors=[]
    page.on('pageerror',e=>errors.push(e.message))
    await login(page)
    const course=(await api(page,'/cursos?size=100')).items.find(c=>c.code==='LAB-AGIL')
    const prefix='/cursos/'+course.id
    if(process.argv.includes('--persistencia')){
      const prior=JSON.parse(fs.readFileSync(output,'utf8'))
      const saved=await api(page,'/planes/'+prior.sent.id)
      assert.equal(saved.summary.state,'Enviado')
      assert.equal(saved.attempts,1)
      assert.ok(saved.mailbox?.subject.includes(course.name))
      const history=await api(page,prefix+'/planes?studentId='+saved.summary.studentId+'&size=100')
      assert.deepEqual(history.items.filter(p=>p.seriesId===saved.summary.seriesId).map(p=>p.version).sort(),[1,2,3])
      await page.goto(origin+'/recomendaciones?curso='+course.id+'&estudiante='+saved.summary.studentId+'&plan='+saved.summary.id)
      await page.getByRole('dialog').getByText('Correo simulado',{exact:false}).waitFor()
      prior.persistence={verified:true,versions:3,storedDeliveries:saved.attempts}
      fs.writeFileSync(output,JSON.stringify(prior,null,2)+'\n')
      console.log('APROBADO historial y buzón conservados tras el reinicio')
      return
    }
    const run=await sync(page,course.id)
    const roster=(await api(page,prefix+'/estudiantes?size=100')).items
    const ana=roster.find(s=>s.name==='Ana Luna'), sofia=roster.find(s=>s.name==='Sofía Naranjo')
    const profile=id=>api(page,prefix+'/estudiantes/'+id+'/seguimiento')
    const original=await profile(ana.id)
    const summary=origin+'/recomendaciones?curso='+course.id+'&estudiante='+ana.id
    const dlg=page.getByRole('dialog')
    let analysis,draft,previousDelivery,previousRejected
    if(process.argv.includes('--continuar')){
      const versions=(await api(page,prefix+'/planes?studentId='+ana.id+'&size=100')).items
      analysis=await api(page,'/planes/'+versions.find(v=>v.kind==='analysis').id)
      for(const v of versions.filter(v=>v.kind==='plan'&&v.version===1&&v.days===5&&
          (v.state==='Pendiente de revisión'||v.superseded))){
        const saved=await api(page,'/planes/'+v.id)
        const receipt=versions.find(r=>r.seriesId===v.seriesId&&r.version===2&&r.state==='Enviado')
        const review=versions.find(r=>r.seriesId===v.seriesId&&r.version===3&&r.state==='Rechazado')
        if(saved.document.proposal.options.minutes===45&&(!v.superseded||receipt)){
          draft=saved
          if(receipt)previousDelivery=await api(page,'/planes/'+receipt.id)
          if(review)previousRejected=await api(page,'/planes/'+review.id)
          break
        }
      }
      assert.ok(draft,'Se necesita el plan de 45 minutos verificado en la interfaz')
      await page.goto(summary+'&plan='+draft.summary.id)
    }else{
    await page.goto(origin+'/recomendaciones?curso='+course.id)
    await page.getByRole('button',{name:'Generar propuestas',exact:true}).waitFor()
    await page.getByRole('button',{name:'Por estudiante',exact:true}).click()
    await page.getByRole('textbox',{name:'Buscar estudiante'}).fill('Luna')
    await page.getByRole('button',{name:/Ana Luna/}).click()
    await page.getByRole('heading',{name:'Ana Luna',exact:true}).waitFor()
    await page.getByLabel('Componente',{exact:true}).selectOption('APE')
    analysis=await next(page,r=>r.url().endsWith(prefix+'/planes'),
      ()=>page.getByRole('button',{name:'Generar recomendaciones personalizadas',exact:true}).click())
    await page.getByRole('dialog').getByRole('button',{name:'Cerrar',exact:true}).click()
    await page.getByRole('dialog').waitFor({state:'hidden'})
    await page.getByLabel('Duración',{exact:true}).selectOption('5')
    await page.getByLabel('Minutos por día',{exact:true}).fill('45')
    await page.getByLabel('Instrucciones adicionales',{exact:true}).fill('Priorizar la práctica guiada.')
    assert.equal(await page.getByLabel('Minutos por día',{exact:true}).inputValue(),'45')
    draft=await next(page,r=>r.url().endsWith(prefix+'/planes'),
      ()=>page.getByRole('button',{name:'Generar plan de estudio personalizado',exact:true}).click())
    }
    assert.equal(analysis.summary.kind,'analysis')
    const grounding=verifyGrounding(analysis,original)
    assert.ok(analysis.document.proposal.evidence.filter(e=>e.id.startsWith('A')).every(e=>e.component==='APE'))
    console.log('APROBADO recomendaciones individuales con evidencia de APE')
    await dlg.getByRole('heading',{name:'Cronograma diario'}).waitFor()
    assert.equal(draft.summary.state,'Pendiente de revisión')
    assert.equal(draft.document.proposal.options.minutes,45)
    assert.equal(draft.document.proposal.options.days,5)
    verifyGrounding(draft,original)
    console.log('APROBADO plan individual de cinco días y 45 minutos')
    await api(page,'/planes/'+draft.summary.id+'/envio',409,{revision:draft.summary.revision,confirmed:true})
    const draftPages=await savePdf(page,dlg.getByRole('link',{name:'Descargar PDF'}),evidence('plan-estudio-pendiente.pdf'),
      ['PLAN DE ESTUDIO PERSONALIZADO','Diagnóstico académico','Cronograma diario','Pendiente de revisión'])
    await page.setViewportSize({width:390,height:844})
    await dlg.screenshot({path:evidence('plan-estudio-movil.png')})
    assert.ok(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth))
    await page.setViewportSize({width:1440,height:940})
    let sent,repeated,approvalRevision,approvedState
    if(previousDelivery){
      sent=previousDelivery
      approvalRevision=sent.summary.revision-1
      approvedState=sent.summary.reviewed?'Aprobado':null
      const route='/planes/'+sent.summary.id+'/envio'
      await page.goto(summary+'&plan='+sent.summary.id)
      if(sent.summary.superseded){
        assert.ok(previousRejected)
        await api(page,route,409,{revision:approvalRevision,confirmed:true})
        repeated=sent
      }else{
        ;[sent,repeated]=await Promise.all([api(page,route,200,{revision:approvalRevision,confirmed:true}),
          api(page,route,200,{revision:approvalRevision,confirmed:true})])
      }
    }else{
      await dlg.getByRole('button',{name:'Editar contenido',exact:true}).click()
      await dlg.getByLabel('Diagnóstico',{exact:true}).fill(draft.document.proposal.text.diagnosis+' Revisado para la práctica guiada.')
      const edited=await next(page,r=>r.url().endsWith('/planes/'+draft.summary.id)&&r.request().method()==='PATCH',
        ()=>dlg.getByRole('button',{name:'Guardar nueva versión',exact:true}).click())
      assert.equal(edited.summary.version,2)
      assert.equal(edited.summary.state,'Pendiente de revisión')
      await dlg.getByRole('button',{name:'Aprobar plan',exact:true}).click()
      await dlg.getByLabel('Comentarios de revisión').fill('Aprobado después de contrastar la evidencia de Moodle.')
      const approval=await next(page,r=>r.url().endsWith('/revision'),()=>dlg.getByRole('button',{name:'Aprobar sin enviar'}).click())
      assert.equal(approval.summary.state,'Aprobado')
      assert.ok(!approval.mailbox&&approval.summary.reviewed)
      approvalRevision=approval.summary.revision
      approvedState=approval.summary.state
      await api(page,'/planes/'+approval.summary.id+'/envio',400,{revision:approvalRevision,confirmed:false})
      await dlg.getByRole('button',{name:'Enviar por correo',exact:true}).click()
      const route='/planes/'+approval.summary.id+'/envio'
      const duplicate=page.waitForRequest(r=>r.url().endsWith(route)&&r.method()==='POST')
        .then(()=>api(page,route,200,{revision:approvalRevision,confirmed:true}))
      sent=await next(page,r=>r.url().endsWith(route),()=>dlg.getByRole('button',{name:'Confirmar envío simulado'}).click())
      repeated=await duplicate
    }
    assert.equal(approvedState,'Aprobado')
    assert.ok(sent.document.proposal.text.diagnosis.includes('Revisado para la práctica guiada'))
    assert.deepEqual(sent.document.proposal.evidence,draft.document.proposal.evidence)
    const destination='/planes/'+sent.summary.id+'/envio'
    const replay=sent.summary.superseded?sent:await api(page,destination,200,{revision:approvalRevision,confirmed:true})
    for(const result of [sent,repeated,replay]){
      assert.equal(result.summary.state,'Enviado');assert.equal(result.summary.deliveryStatus,'Simulado')
      assert.equal(result.attempts,1)
      assert.equal(result.summary.delivered.replace(/Z$/,''),sent.summary.delivered.replace(/Z$/,''))
    }
    const reader=await fetch('http://127.0.0.1:8080/webservice/rest/server.php',{method:'POST',body:new URLSearchParams({
      wsfunction:'core_enrol_get_enrolled_users',wstoken:privateFile('moodle-token.secret'),moodlewsrestformat:'json',courseid:'2'})})
    const moodleStudent=(await reader.json()).find(u=>u.fullname===ana.name)
    assert.ok(moodleStudent?.email&&sent.mailbox.to===moodleStudent.email,'El destinatario tiene que venir de Moodle')
    assert.ok(sent.mailbox.body.includes('Hola, '+ana.name)&&sent.mailbox.body.includes(sent.document.teacher))
    await dlg.getByText('Correo simulado',{exact:false}).click()
    const approvedPages=await savePdf(page,dlg.getByRole('link',{name:'Adjunto aprobado'}),evidence('plan-estudio-aprobado.pdf'),
      ['Aprobado','Evidencias y recursos de Moodle','Día 5'])

    let rejected=previousRejected
    if(!rejected){
      await dlg.getByRole('button',{name:'Editar contenido',exact:true}).click()
      const newVersion=await next(page,r=>r.url().endsWith('/planes/'+sent.summary.id)&&r.request().method()==='PATCH',
        ()=>dlg.getByRole('button',{name:'Guardar nueva versión',exact:true}).click())
      assert.equal(newVersion.summary.version,3)
      assert.equal(newVersion.summary.state,'Pendiente de revisión')
      await api(page,destination,409,{revision:sent.summary.revision,confirmed:true})
      await dlg.getByRole('button',{name:'Rechazar plan',exact:true}).click()
      await dlg.getByLabel('Comentarios de revisión').fill('Requiere revisar los ejercicios antes de una nueva propuesta.')
      rejected=await next(page,r=>r.url().endsWith('/revision'),()=>dlg.getByRole('button',{name:'Confirmar rechazo'}).click())
    }
    assert.equal(rejected.summary.state,'Rechazado')
    assert.ok(rejected.comments.includes('Requiere revisar')&&!rejected.mailbox)
    await api(page,'/planes/'+rejected.summary.id+'/envio',409,{revision:rejected.summary.revision,confirmed:true})
    await dlg.getByRole('button',{name:'Cerrar',exact:true}).click()
    await dlg.waitFor({state:'hidden'})
    await page.getByLabel('Estado del plan').selectOption('Rechazado')
    await page.getByRole('row',{name:/Ana Luna.*Rechazado/}).waitFor()
    console.log('APROBADO edición, aprobación, rechazo, PDF, confirmación y envío concurrente')

    await page.goto(origin+'/asistente?curso='+course.id)
    const question=page.getByRole('textbox',{name:'Pregunta para UTAIA Assistant'})
    async function ask(q){
      await question.fill(q)
      const request=page.waitForResponse(r=>r.url().endsWith('/agente/consultas/flujo')&&r.request().method()==='POST',{timeout:120000})
      await page.getByRole('button',{name:'Enviar pregunta'}).click()
      const response=await request
      assert.equal(response.status(),200)
      const exchange=page.locator('article.chat-exchange').filter({has:page.getByText(q,{exact:true})})
      await exchange.getByRole('link',{name:/Revisar plan|Revisar refuerzo/}).first().waitFor({timeout:125000})
      const chat=(await api(page,'/agente/conversaciones')).find(c=>c.courseId===course.id)
      const saved=(await api(page,'/agente/conversaciones/'+chat.id)).messages.findLast(m=>m.question===q)
      assert.ok(saved?.response.savedPlans?.length)
      await exchange.getByText(saved.response.answer,{exact:true}).waitFor()
      return saved.response
    }
    const requestFirst='Genera un plan de estudio de tres días para Sofía Naranjo con cuarenta y cinco minutos diarios.'
    let first
    if(process.argv.includes('--continuar')){
      const chat=(await api(page,'/agente/conversaciones')).find(c=>c.courseId===course.id&&c.title.startsWith('Genera un plan de estudio de tres días para Sofía'))
      if(chat){
        const messages=(await api(page,'/agente/conversaciones/'+chat.id)).messages
        if(messages.length===1&&messages[0].response.savedPlans?.length){
          await page.getByRole('button',{name:/Genera un plan de estudio de tres días para Sofía/}).first().click()
          first=messages[0].response
        }
      }
    }
    first??=await ask(requestFirst)
    const firstPlan=await api(page,'/planes/'+first.savedPlans[0].id)
    assert.equal(firstPlan.summary.studentId,sofia.id)
    assert.equal(firstPlan.document.proposal.options.minutes,45)
    const secondGrounding=verifyGrounding(firstPlan,await profile(sofia.id))
    assert.notDeepEqual(firstPlan.document.proposal.text.recommendations.map(r=>r.activity),draft.document.proposal.text.recommendations.map(r=>r.activity))
    await page.getByRole('link',{name:/Revisar plan · Sofía Naranjo · v1/}).waitFor()
    const revised=await ask('Modifica el plan anterior para que el estudiante estudie treinta minutos diarios.')
    const revision=await api(page,'/planes/'+revised.savedPlans[0].id)
    assert.equal(revision.summary.seriesId,firstPlan.summary.seriesId)
    assert.equal(revision.summary.version,2)
    assert.ok(revision.document.proposal.text.schedule.every(d=>d.minutes===30))
    const follow=await ask('¿Qué actividades debería realizar para mejorar su rendimiento en APE?')
    const followPlan=await api(page,'/planes/'+follow.savedPlans[0].id)
    assert.equal(followPlan.summary.studentId,sofia.id)
    assert.equal(followPlan.document.proposal.options.component,'APE')
    await page.getByRole('button',{name:'Nueva conversación',exact:true}).click()
    const ranked=await ask('Genera un plan personalizado para los tres estudiantes con menor promedio.')
    const grades=(await api(page,prefix+'/evaluacion')).students.filter(s=>s.final!=null).sort((a,b)=>a.final-b.final).slice(0,3)
    assert.deepEqual(ranked.savedPlans.map(s=>s.studentId),grades.map(s=>s.id))
    assert.ok([grounding.modelApplied,secondGrounding.modelApplied,ranked.modelApplied].some(Boolean),'Ollama debe intervenir en alguna propuesta')
    console.log('APROBADO planes distintos, conversación, revisión contextual y selección de tres estudiantes')

    await page.goto(origin+'/informes?curso='+course.id)
    await page.getByLabel('Tipo de informe',{exact:true}).selectOption('plan-estudio')
    await page.getByRole('heading',{name:'Planes de estudio exportables',exact:true}).waitFor()
    await page.getByRole('link',{name:'Abrir plan',exact:true}).first().waitFor()
    await page.goto(origin+'/recomendaciones?curso='+course.id+'&estudiante='+sofia.id+'&plan='+revision.summary.id)
    await dlg.getByRole('button',{name:'Regenerar propuesta',exact:true}).click()
    await dlg.getByLabel('Duración',{exact:true}).selectOption('14')
    const regenerated=await next(page,r=>r.url().endsWith('/regenerar'),
      ()=>dlg.getByRole('button',{name:'Generar nueva versión',exact:true}).click())
    assert.equal(regenerated.summary.version,3)
    assert.equal(regenerated.summary.state,'Pendiente de revisión')
    assert.equal(regenerated.document.proposal.text.schedule.length,14)
    const longPdf=await savePdf(page,dlg.getByRole('link',{name:'Descargar PDF'}),evidence('plan-estudio-14-dias.pdf'),
      ['Cronograma diario','Día 14','Criterios de seguimiento'])

    const other=await browser.newPage()
    const password=privateFile('setup.env').match(/^UTAIA_DEMO_PASSWORD=(.+)$/m)?.[1].trim()
    await api(other,'/auth/login',200,{email:'docente-b@utaia.demo',password})
    await api(other,prefix+'/planes',403)
    await api(other,prefix+'/planes',403,{studentId:ana.id,options:{}})
    await api(other,'/planes/'+sent.summary.id,404)
    await api(other,'/planes/'+sent.summary.id+'/envio',404,{revision:sent.summary.revision,confirmed:true})
    const demo=(await api(other,'/cursos?size=100')).items.find(c=>c.demo)
    const demoPrefix='/cursos/'+demo.id
    const demoStudent=(await api(other,demoPrefix+'/estudiantes?size=10')).items[0]
    const missing=await api(other,demoPrefix+'/planes',201,{studentId:demoStudent.id,options:{days:3,minutes:20}})
    const missingPath='/planes/'+missing.summary.id
    const reviewed=await api(other,missingPath+'/revision',200,{revision:missing.summary.revision,decision:'Aprobado',comments:'Caso de ausencia de correo.'})
    const failed=await api(other,missingPath+'/envio',200,{revision:reviewed.summary.revision,confirmed:true})
    const tried=await api(other,missingPath+'/envio',200,{revision:failed.summary.revision,confirmed:true})
    assert.equal(tried.summary.state,'Aprobado')
    assert.equal(tried.summary.deliveryStatus,'Fallido')
    assert.equal(tried.attempts,2)
    assert.ok(!tried.mailbox&&tried.deliveryError.includes('Moodle'))
    const peer=await browser.newPage()
    await api(peer,'/auth/demo',200,{})
    if((await api(peer,'/cursos?size=100')).items.some(c=>c.id===course.id)){
      await api(peer,'/planes/'+sent.summary.id,404)
      await api(peer,'/planes/'+sent.summary.id+'/adjunto',404)
    }
    const admin=await browser.newPage()
    const adminPassword=privateFile('setup.env').match(/^UTAIA_ADMIN_PASSWORD=(.+)$/m)?.[1].trim()
    await api(admin,'/auth/login',200,{email:'admin@utaia.demo',password:adminPassword})
    const deliveries=(await api(admin,'/auditoria?type='+encodeURIComponent('Envío de plan')+'&size=100')).items
    const reviews=(await api(admin,'/auditoria?type='+encodeURIComponent('Plan de estudio')+'&size=100')).items
    assert.ok(deliveries.some(x=>x.courseId===course.id&&x.result==='Simulado'))
    assert.ok(reviews.some(x=>x.courseId===course.id&&x.detail.includes('Rechazado')))
    assert.ok([...deliveries,...reviews].every(x=>!x.detail.includes(moodleStudent.email)))
    assert.deepEqual(errors,[])
    fs.writeFileSync(output,JSON.stringify({laboratory:course.code,sync:run.status,analysis:grounding,otherLearner:secondGrounding,
      versions:[draft.summary.state,approvedState,rejected.summary.state],pendingSend:409,rejectedSend:409,
      sent:{id:sent.summary.id,delivery:sent.summary.deliveryStatus,attempts:sent.attempts,recipientMatchesMoodle:true,concurrentRequests:2},
      missingEmail:{attempts:tried.attempts,state:tried.summary.deliveryStatus},permissions:[403,403,404,404],
      assistant:{duration:3,revisionMinutes:30,groupSize:ranked.savedPlans.length},draftPages,approvedPages,longPdf,
      mobileWidth:390,audit:{approvalAndRejection:true,simulated:true,recipientExcluded:true}},null,2)+'\n')
    console.log('APROBADO restricciones, error recuperable y reintento')
  }finally{await browser.close()}
}
main().catch(error=>{console.error(error);process.exitCode=1})
