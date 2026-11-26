const assert=require('node:assert/strict')
const fs=require('node:fs')
const path=require('node:path')
const {createHash,randomUUID}=require('node:crypto')
const root=path.resolve(__dirname,'..')
const runtime=path.join(root,'.runtime')
process.env.PLAYWRIGHT_BROWSERS_PATH??=path.join(runtime,'browsers')
const {chromium}=require(path.join(root,'frontend/node_modules/playwright'))
const origin='http://127.0.0.1:5189'
const output=path.join(runtime,'correo-ui')
fs.mkdirSync(output,{recursive:true})
const file=path.join(output,'resultado.json')
const secret=name=>fs.readFileSync(path.join(runtime,name),'utf8').trim().replace(/^\uFEFF/,'')
const hash=bytes=>createHash('sha256').update(bytes).digest('hex')
const json=async(response,status)=>{
  assert.equal(response.status(),status,response.url()+' '+(response.ok()?'':(await response.text()).slice(0,500)))
  return response.json()
}
const get=(page,url)=>page.request.get(origin+'/api'+url,{timeout:15000}).then(r=>json(r,200))
const post=(page,url,data,status=200)=>page.request.post(origin+'/api'+url,{timeout:500000,data}).then(r=>json(r,status))
async function login(page,email,password,destination){
  await page.goto(origin+'/login')
  await page.getByLabel('Correo electrónico').fill(email)
  await page.getByLabel('Contraseña').fill(password)
  await Promise.all([page.waitForURL('**/'+destination),page.getByRole('button',{name:'Ingresar',exact:true}).click()])
}
async function submit(page,route,trigger,status=200,method='POST'){
  const waiting=page.waitForResponse(r=>r.url().endsWith(route)&&r.request().method()===method,{timeout:510000})
  await trigger()
  return json(await waiting,status)
}
async function searchAssistant(page,courseId,question){
  const response=await post(page,'/agente/consultas',{courseId,question})
  assert.ok(Array.isArray(response.response.tools))
  return response.response
}

async function main(){
  const browser=await chromium.launch()
  try{
    const page=await browser.newPage({viewport:{width:1366,height:900}})
    page.setDefaultTimeout(15000)
    await login(page,'docente-lab@utaia.demo',secret('utaia-teacher.secret'),'cursos')
    const course=(await get(page,'/cursos?size=100')).items.find(c=>c.code==='LAB-AGIL')
    const prefix='/cursos/'+course.id
    const recorded=process.argv.includes('--persistencia')?JSON.parse(fs.readFileSync(file,'utf8')):null
    const historyOnly=process.argv.includes('--historial')
    const studentName=recorded?.student??(process.argv.includes('--continuar')||historyOnly?'Ariel Soto':'Ana Luna')
    const student=(await get(page,prefix+'/estudiantes?size=100')).items.find(s=>s.name===studentName)
    const dashboard=origin+'/recomendaciones?curso='+course.id+'&estudiante='+student.id+'&plan='
    const dialog=page.getByRole('dialog')
    if(process.argv.includes('--generacion')){
      await page.goto(origin+'/asistente?curso='+course.id)
      const question='Prepara un plan de estudio de tres días para Ariel Soto en AA.'
      await page.getByRole('textbox',{name:'Pregunta para UTAIA Assistant'}).fill(question)
      await page.getByRole('button',{name:'Enviar pregunta'}).click()
      const answer=page.locator('article.chat-exchange').filter({has:page.getByText(question,{exact:true})})
      const link=answer.getByRole('link',{name:/Revisar plan.*Ariel Soto/})
      await link.waitFor({timeout:250000})
      const id=new URL(await link.getAttribute('href'),origin).searchParams.get('plan')
      const plan=await get(page,'/planes/'+id)
      assert.equal(plan.summary.state,'Pendiente de revisión')
      assert.equal(plan.document.proposal.generation,'qwen3')
      assert.equal(plan.document.proposal.options.component,'AA')
      assert.equal(plan.document.proposal.text.schedule.length,3)
      assert.equal(plan.attempts,0)
      fs.writeFileSync(path.join(output,'generacion.json'),JSON.stringify({
        planId:id,model:plan.document.proposal.model,days:3,component:'AA',state:plan.summary.state,attempts:0},null,2)+'\n')
      console.log('APROBADO generación de un plan nuevo con Qwen3 y entrega pendiente de revisión')
      return
    }
    if(process.argv.includes('--persistencia')){
      const results=recorded
      const state=await get(page,'/planes/'+results.ids.sent)
      const history=await get(page,'/planes/'+results.ids.sent+'/intentos')
      assert.equal(state.summary.state,'Enviado')
      assert.equal(history.length,1)
      const attachment=await page.request.get(origin+'/api/planes/'+results.ids.sent+'/adjunto')
      assert.equal(hash(await attachment.body()),results.attachmentSha256)
      const plans=(await get(page,prefix+'/planes?studentId='+student.id+'&size=100')).items
      assert.equal(plans.find(p=>p.id===results.ids.rejected).state,'Rechazado')
      results.persistence={verified:true,oneAttempt:true,unchangedAttachment:true}
      fs.writeFileSync(file,JSON.stringify(results,null,2)+'\n')
      console.log('APROBADO notificaciones, intentos y PDF conservados tras reiniciar')
      return
    }
    const moodle=await fetch('http://127.0.0.1:8080/webservice/rest/server.php',{method:'POST',signal:AbortSignal.timeout(20000),body:new URLSearchParams({
      wsfunction:'core_enrol_get_enrolled_users',wstoken:secret('moodle-token.secret'),moodlewsrestformat:'json',courseid:'2'
    })})
    const moodleContact=(await moodle.json()).find(s=>s.fullname===student.name)?.email
    assert.ok(moodleContact)
    console.log('Matrícula y correo contrastados con Moodle.')
    let draft,route,preview,exact,sent,combined,rejected
    let generatedHere=false
    if(historyOnly){
      const plans=(await get(page,prefix+'/planes?studentId='+student.id+'&size=100')).items
      for(const row of plans.filter(p=>p.state==='Rechazado')){
        const candidate=await get(page,'/planes/'+row.id)
        if(candidate.comments==='Revisión de prueba. Hace falta acordar una fecha de tutoría.'){
          rejected=candidate
          break
        }
      }
      assert.ok(rejected,'Falta el plan rechazado en el recorrido de correo.')
      const series=plans.filter(row=>row.seriesId===rejected.summary.seriesId&&row.state==='Enviado').sort((a,b)=>a.version-b.version)
      assert.equal(series.length,2)
      route='/planes/'+series[0].id
      sent=await get(page,route)
      combined=await get(page,'/planes/'+series[1].id)
      preview=await get(page,route+'/correo')
      assert.equal(preview.message.to,moodleContact)
      exact=fs.readFileSync(path.join(output,'aprobado.pdf'))
      assert.deepEqual(await (await page.request.get(origin+'/api'+route+'/adjunto')).body(),exact)
      assert.equal((await get(page,route+'/intentos')).length,1)
      assert.equal(sent.attempts,1)
      assert.equal(combined.attempts,1)
      assert.notEqual(sent.mailbox.messageId,combined.mailbox.messageId)
    }else {
      if(process.argv.includes('--continuar')){
        const plans=(await get(page,prefix+'/planes?studentId='+student.id+'&size=100')).items
        for(const row of plans.filter(p=>p.kind==='plan'&&p.state==='Pendiente de revisión'&&!p.superseded)){
          const candidate=await get(page,'/planes/'+row.id)
          if(candidate.document.proposal.generation==='qwen3'){draft=candidate;break}
        }
      }
      if(!draft){
        await page.goto(dashboard)
        await page.getByLabel('Duración',{exact:true}).selectOption('3')
        await page.getByLabel('Componente',{exact:true}).selectOption('APE')
        console.log('Generando el plan en Qwen3.')
        draft=await submit(page,prefix+'/planes',()=>page.getByRole('button',{name:'Generar plan de estudio personalizado'}).click(),201)
        assert.equal(draft.document.proposal.generation,'qwen3')
        generatedHere=true
      }else await page.goto(dashboard+draft.summary.id)
      assert.equal(draft.summary.state,'Pendiente de revisión')
      assert.ok(draft.document.proposal.text.schedule.length>=3)
      console.log('Plan disponible para revisión.')
      route='/planes/'+draft.summary.id
      await post(page,route+'/envio',{revision:draft.summary.revision,confirmed:true},409)
      preview=await get(page,route+'/correo')
      assert.equal(preview.message.to,moodleContact)
      assert.equal(preview.hasPhoto,student.hasPhoto)
      assert.ok(preview.canSend&&preview.mode==='Simulado')
      await dialog.getByRole('button',{name:'Aprobar plan',exact:true}).click()
      await dialog.getByText('Modo simulado',{exact:true}).waitFor()
      await dialog.getByText('Vista previa del PDF adjunto',{exact:true}).click()
      const inline=await page.request.get(origin+'/api'+route+'/correo/pdf')
      assert.equal(inline.status(),200)
      assert.match(inline.headers()['content-type'],/application\/pdf/)
      await dialog.frameLocator('iframe[title="Vista previa del correo"]').getByRole('heading',{name:'Motivo académico'}).waitFor()
      await page.setViewportSize({width:390,height:844})
      await dialog.getByRole('heading',{name:'Confirmar aprobación del plan'}).scrollIntoViewIfNeeded()
      assert.ok(await dialog.evaluate(el=>el.scrollWidth<=el.clientWidth+1))
      await page.screenshot({path:path.join(output,'movil.png'),mask:[dialog.locator('.study-mail-approval .study-person')]})
      await page.setViewportSize({width:1366,height:900})
      const approved=await submit(page,route+'/revision',()=>dialog.getByRole('button',{name:'Aprobar sin enviar'}).click())
      assert.equal(approved.summary.state,'Aprobado')
      assert.equal(approved.attempts,0)
      assert.equal(approved.mailbox,null)
      assert.equal((await get(page,route+'/intentos')).length,0)
      await post(page,route+'/envio',{revision:approved.summary.revision,confirmed:false},400)
      const approvedPdf=await page.request.get(origin+'/api'+route+'/pdf')
      assert.equal(approvedPdf.status(),200)
      exact=await approvedPdf.body()
      fs.writeFileSync(path.join(output,'aprobado.pdf'),exact)
      await dialog.getByRole('button',{name:'Enviar por correo',exact:true}).click()
      const current=await get(page,route+'/correo')
      const payload={revision:approved.summary.revision,confirmed:true,token:current.token}
      const ui=submit(page,route+'/envio',()=>dialog.getByRole('button',{name:'Confirmar envío simulado'}).click())
      const [browserSend,replay]=await Promise.all([ui,post(page,route+'/envio',payload)])
      sent=browserSend
      assert.equal(sent.summary.state,'Enviado')
      assert.equal(replay.attempts,1)
      assert.equal(sent.mailbox.mode,'Simulado')
      assert.equal(sent.mailbox.to,moodleContact)
      const attachment=await page.request.get(origin+'/api'+route+'/adjunto')
      assert.deepEqual(await attachment.body(),exact)
      const attempts=await get(page,route+'/intentos')
      assert.equal(attempts.length,1)
      assert.equal(attempts[0].messageId,sent.mailbox.messageId)
      assert.ok(attempts[0].finished)
      const edit=async currentPlan=>{
        await dialog.getByRole('button',{name:'Editar contenido',exact:true}).click()
        return submit(page,'/planes/'+currentPlan.summary.id,()=>dialog.getByRole('button',{name:'Guardar nueva versión'}).click(),201,'PATCH')
      }
      const second=await edit(sent)
      await dialog.getByRole('button',{name:'Aprobar plan',exact:true}).click()
      combined=await submit(page,'/planes/'+second.summary.id+'/revision',()=>dialog.getByRole('button',{name:'Aprobar y enviar por correo'}).click())
      assert.equal(combined.summary.state,'Enviado')
      assert.equal(combined.attempts,1)
      assert.ok(combined.summary.reviewed)
      assert.notEqual(combined.mailbox.messageId,sent.mailbox.messageId)
      const draft3=await edit(combined)
      await dialog.getByRole('button',{name:'Rechazar plan',exact:true}).click()
      await dialog.getByLabel('Comentarios de revisión').fill('Revisión de prueba. Hace falta acordar una fecha de tutoría.')
      rejected=await submit(page,'/planes/'+draft3.summary.id+'/revision',()=>dialog.getByRole('button',{name:'Confirmar rechazo'}).click())
      assert.equal(rejected.summary.state,'Rechazado')
      assert.equal(rejected.attempts,0)
      await post(page,'/planes/'+rejected.summary.id+'/envio',{revision:rejected.summary.revision,confirmed:true},409)
    }
    const photoStudent=(await get(page,prefix+'/estudiantes?size=100')).items.find(s=>s.name==='Ana Luna'&&s.hasPhoto)
    assert.ok(photoStudent)
    const photoPlans=await get(page,prefix+'/planes?studentId='+photoStudent.id+'&size=100')
    const photoPlan=photoPlans.items.find(row=>row.kind==='plan'&&row.state==='Pendiente de revisión'&&!row.superseded)
    assert.ok(photoPlan)
    await page.goto(origin+'/recomendaciones?curso='+course.id+'&estudiante='+photoStudent.id+'&plan='+photoPlan.id)
    await dialog.getByRole('button',{name:'Aprobar plan',exact:true}).click()
    const image=dialog.locator('.study-mail-approval img')
    await image.waitFor()
    await page.waitForFunction(()=>document.querySelector('.study-mail-approval img')?.naturalWidth>0)
    await page.goto(origin+'/notificaciones?curso='+course.id)
    await page.getByRole('heading',{name:'Notificaciones',exact:true}).waitFor()
    await page.getByLabel('Estudiante',{exact:true}).fill(student.name)
    await page.getByLabel('Modalidad',{exact:true}).selectOption('Simulado')
    await page.getByRole('button',{name:'Ver notificación',exact:false}).first().click()
    await page.getByRole('heading',{name:'Historial de intentos'}).waitFor()
    assert.ok(await page.getByRole('dialog').getByText('Intento 1 · Simulado',{exact:true}).isVisible())
    const answer=await searchAssistant(page,course.id,'¿Qué recomendaciones se han enviado a '+student.name+'?')
    assert.ok(answer.tools.some(t=>t.name==='consultar_notificaciones'))
    assert.ok(answer.tables[0].rows.some(r=>r['Estudiante']===student.name&&r['Envío']==='Simulado'))
    assert.doesNotMatch(JSON.stringify(answer),/@[\w.-]+\.[a-z]+/i)
    const manual=await searchAssistant(page,course.id,'Envía por correo el plan aprobado.')
    assert.equal(manual.tools.length,0)
    const teacherCheck=await page.request.get(origin+'/api/correo/estado')
    assert.equal(teacherCheck.status(),403)
    const other=await browser.newPage()
    const settings=Object.fromEntries(secret('setup.env').split(/\r?\n/).map(x=>x.split(/=(.*)/s).slice(0,2)))
    await post(other,'/auth/login',{email:'docente-b@utaia.demo',password:settings.UTAIA_DEMO_PASSWORD})
    assert.equal((await other.request.get(origin+'/api'+route+'/correo')).status(),404)
    assert.equal((await other.request.get(origin+'/api/notificaciones?courseId='+course.id)).status(),403)
    const admin=await browser.newPage()
    await login(admin,'admin@utaia.demo',settings.UTAIA_ADMIN_PASSWORD,'admin')
    await admin.goto(origin+'/correo')
    const cfg=await get(admin,'/correo/estado')
    assert.equal(cfg.mode,'Simulado')
    assert.equal(cfg.credentialsAvailable,false)
    const failure=await submit(admin,'/correo/comprobar',()=>admin.getByRole('button',{name:'Probar conexión SMTP'}).click())
    assert.equal(failure.status,'Fallido')
    assert.equal((await get(admin,'/correo/estado')).lastCheck.status,'Fallido')
    assert.ok(await admin.getByRole('button',{name:'Enviar correo de prueba',exact:true}).isDisabled())
    await post(admin,'/correo/prueba',{requestId:randomUUID(),to:'fixture@example.test',confirmed:true},409)
    const result={student:student.name,ids:{sent:sent.summary.id,combined:combined.summary.id,rejected:rejected.summary.id},
      mode:'Simulado',moodleContactMatched:true,qwen3Plan:true,generatedHere,authorizedPhotoRendered:true,mobileWidth:390,approvedWithoutMail:true,
      approvedAndMailed:true,pendingBlocked:409,rejectedBlocked:409,unconfirmedBlocked:400,attempts:1,
      attachmentSha256:hash(exact),exactApprovedAttachment:true,teacherAdminDenied:403,otherCourseDenied:403,
      assistantReadOnly:true,smtpCredentialError:true,realSendBlocked:409}
    fs.writeFileSync(file,JSON.stringify(result,null,2)+'\n')
    console.log('APROBADO Moodle, aprobación, mensaje, PDF, envío simulado, concurrencia, permisos y configuración SMTP')
  }finally{await browser.close()}
}
main().catch(error=>{console.error(error);process.exitCode=1})
