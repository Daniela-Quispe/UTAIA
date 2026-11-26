const fs=require('node:fs')
const path=require('node:path')
const assert=require('node:assert/strict')
const {execFileSync}=require('node:child_process')
const root=path.resolve(__dirname,'..')
process.env.PLAYWRIGHT_BROWSERS_PATH??=path.join(root,'.runtime/browsers')
const {chromium}=require(path.join(root,'frontend/node_modules/playwright'))
const api='http://127.0.0.1:5189'
const moodle='http://127.0.0.1:8080'
const secret=file=>fs.readFileSync(path.join(root,'.runtime',file),'utf8').trim()
const records=[]
const extended=process.argv.includes('--ampliada')
const cancelOnly=process.argv.includes('--cancelar')
const scaleTen=process.argv.includes('--escala10')
const pause=ms=>new Promise(resolve=>setTimeout(resolve,ms))
const exact=(n)=>Number(n).toFixed(2).replace('.',',')
const near=(a,b,t=.012)=>assert.ok(typeof a==='number'&&Math.abs(a-b)<=t,String(a)+' != '+b)
async function get(page,url){
  const r=await page.request.get(api+'/api'+url)
  assert.equal(r.status(),200,await r.text())
  return r.json()
}
async function rest(wsfunction,args){
  const r=await fetch(moodle+'/webservice/rest/server.php',{method:'POST',body:new URLSearchParams({
    wstoken:secret('moodle-token.secret'),wsfunction,moodlewsrestformat:'json',...args})})
  const x=await r.json()
  assert.ok(!x.errorcode,String(x.errorcode))
  return x
}
async function teacher(app){
  await app.goto(api+'/login')
  await app.getByLabel('Correo electrónico').fill('docente-lab@utaia.demo')
  await app.getByLabel('Contraseña').fill(secret('utaia-teacher.secret'))
  await Promise.all([app.waitForURL('**/cursos'),app.getByRole('button',{name:'Ingresar',exact:true}).click()])
}
async function sync(page,courseId){
  const prefix='/cursos/'+courseId
  const posted=page.waitForResponse(r=>r.url().endsWith(prefix+'/sincronizar')&&r.request().method()==='POST')
  await page.getByRole('button',{name:'Sincronizar con Moodle',exact:true}).click()
  const ack=await posted
  assert.equal(ack.status(),202)
  const run=await ack.json()
  for(let i=0;i<105;i++){
    const current=await get(page,prefix+'/sincronizaciones/'+run.id)
    if(current.finished){
      assert.equal(current.status,'Exitosa',JSON.stringify(current.errors))
      await page.getByRole('button',{name:'Sincronizar con Moodle',exact:true}).waitFor()
      return current
    }
    await pause(650)
  }
  throw new Error('La sincronización no terminó.')
}

async function verifyScaledCourses(app,courses){
  const remote=await rest('core_course_get_courses')
  const evidence=[]
  for(const current of courses.filter(c=>['LAB-AGIL','LAB-ARQ'].includes(c.code))){
    const courseId=remote.find(c=>c.shortname===current.code).id
    await app.goto(api+'/calificaciones?curso='+current.id)
    const synced=await sync(app,current.id)
    const route='/cursos/'+current.id+'/evaluacion'
    const book=await get(app,route)
    const lms=await rest('gradereport_user_get_grade_items',{courseid:courseId,userid:0})
    assert.equal(lms.usergrades.length,book.students.length)
    for(const student of book.students){
      const source=lms.usergrades.find(row=>row.userfullname===student.name).gradeitems
      const {details}=await get(app,route+'?studentId='+student.id)
      for(const partial of details.parts)for(const component of partial.components)for(const item of component.items){
        const live=source.find(row=>row.id===item.moodleId)
        assert.equal(item.max,10)
        assert.equal(live.grademax,10)
        assert.equal(item.grade,live.graderaw??null)
        if(item.grade===null)assert.equal(item.points,null)
        else near(item.points,item.grade/10*item.contribution,.00002)
        if(component.code==='ACD')assert.equal(item.contribution,2)
      }
      const lmsFinal=source.find(row=>row.itemtype==='course').graderaw??null
      if(lmsFinal===null)assert.equal(details.final,null)
      else near(details.final,lmsFinal)
    }
    evidence.push({course:current.code,students:book.students.length,records:synced.grades})
  }
  assert.equal(evidence.length,2)
  return evidence
}
function findTable(answer,regexp){const table=answer.tables.find(t=>regexp.test(t.title));assert.ok(table,String(regexp));return table.rows}
function includes(answer,...terms){for(const term of terms)assert.ok(answer.answer.includes(term),answer.answer+' no incluye '+term)}
function pdfText(filename){
  return execFileSync('python',['-c','import sys; from pypdf import PdfReader; print("\\n".join(p.extract_text() for p in PdfReader(sys.argv[1]).pages))',filename],
    {encoding:'utf8',env:{...process.env,PYTHONIOENCODING:'utf-8'}})
}

async function main(){
  const browser=await chromium.launch()
  try{
    const courseContext=await browser.newContext({viewport:{width:1440,height:920},acceptDownloads:true})
    const app=await courseContext.newPage()
    const pageErrors=[]
    app.on('pageerror',error=>pageErrors.push(error.message))
    await app.addInitScript(()=>{
      window.__academicChunks=[]
      const real=window.fetch.bind(window)
      window.fetch=async(...inputs)=>{
        const response=await real(...inputs)
        if(String(inputs[0]).endsWith('/agente/consultas/flujo')&&response.ok){
          const reader=response.clone().body.getReader(), decoder=new TextDecoder()
          void (async()=>{
            let pending=''
            try{
              for(;;){
                const {value,done}=await reader.read()
                if(done)break
                pending+=decoder.decode(value,{stream:true})
                let end=pending.indexOf('\n')
                while(end>=0){
                  const row=pending.slice(0,end).trim()
                  pending=pending.slice(end+1)
                  if(row)window.__academicChunks.push({type:JSON.parse(row).type,ms:performance.now()})
                  end=pending.indexOf('\n')
                }
              }
            }catch{}
          })()
        }
        return response
      }
    })
    await teacher(app)
    const courses=(await get(app,'/cursos?size=100')).items
    const course=courses.find(c=>c.code==='LAB-AGIL')
    assert.ok(course)
    const equivalence=scaleTen?await verifyScaledCourses(app,courses):[]
    const prefix='/cursos/'+course.id
    const book=await get(app,prefix+'/evaluacion')
    const ana=book.students.find(s=>s.name==='Ana Luna')
    const individual=async id=>(await get(app,prefix+'/evaluacion?studentId='+id)).details
    const official=await individual(ana.id)
    if(scaleTen){
      await app.goto(api+'/calificaciones?curso='+course.id)
      await app.getByLabel('Estudiante',{exact:true}).selectOption(String(ana.id))
      await app.locator('summary').filter({hasText:'1P ACD'}).click()
      await app.getByRole('columnheader',{name:'Ponderación',exact:true}).first().waitFor()
      const cells=app.getByRole('row').filter({hasText:'Examen 1'}).locator('td')
      assert.match(await cells.nth(1).textContent(), /\/ 10$/)
      assert.match(await cells.nth(2).textContent(), /50,00 %/)
      assert.match(await cells.nth(3).textContent(), /2,00/)
      console.log('APROBADO Sincronización, columnas y equivalencia con Moodle en ambos cursos')
    }
    await app.goto(api+'/asistente?curso='+course.id)
    await app.getByRole('heading',{name:'UTAIA Assistant',exact:true}).waitFor()
    const questionBox=app.getByRole('textbox',{name:'Pregunta para UTAIA Assistant'})
    const sends=[]
    let conversationId
    async function ask(label,question,check){
      if(sends.length>=17){
        const until=sends[sends.length-17]+61000-Date.now()
        if(until>0)await pause(until)
      }
      const start=Date.now(), from=await app.evaluate(()=>window.__academicChunks.length)
      await questionBox.fill(question)
      const fromNetwork=app.waitForResponse(r=>r.url().endsWith('/agente/consultas/flujo')&&r.request().method()==='POST',{timeout:10000})
      await app.getByRole('button',{name:'Enviar pregunta'}).click()
      sends.push(start)
      const res=await fromNetwork
      assert.equal(res.status(),200)
      const frames=(await res.text()).trim().split('\n').map(JSON.parse)
      const result=frames.at(-1)
      assert.equal(result?.type,'result',JSON.stringify(frames))
      conversationId=result.conversationId
      assert.ok(frames.some(x=>x.type==='delta'))
      assert.ok(frames.some(x=>x.type==='phase')||label==='Saludo y capacidades')
      const answer=result.response
      await app.getByText(answer.answer,{exact:true}).last().waitFor({state:'visible'})
      await check(answer)
      const times=await app.evaluate(n=>window.__academicChunks.slice(n),from)
      const first=times.find(x=>x.type==='delta'), last=times.find(x=>x.type==='result')
      assert.ok(first&&last&&first.ms<=last.ms)
      records.push({label,question,ms:Date.now()-start,firstTextBeforeFinalMs:Math.round(last.ms-first.ms),
        response:answer.answer,tables:answer.tables.map(t=>[t.title,t.rows.length]),charts:answer.charts.map(c=>c.title),
        tools:answer.tools.map(t=>t.name),academic:answer.academic})
      console.log('APROBADO '+label)
      return answer
    }

    if(cancelOnly){
      await ask('Respuesta inicial','¿Cómo se calcula la nota de Ana Luna del primer parcial?',a=>includes(a,'Ana Luna'))
      const route='/agente/conversaciones/'+conversationId
      const before=(await get(app,route)).messages.length
      const from=await app.evaluate(()=>window.__academicChunks.length)
      const timings={streamRequests:0}
      app.on('request',r=>{if(r.url().endsWith('/flujo')){timings.streamRequests++;timings.streamSent=Date.now()}if(r.url().endsWith('/cancelar'))timings.cancelSent=Date.now()})
      await questionBox.fill('Genera recomendaciones pedagógicas personalizadas para cada estudiante.')
      const opened=app.waitForResponse(r=>r.url().endsWith('/agente/consultas/flujo')&&r.request().method()==='POST')
      await app.getByRole('button',{name:'Enviar pregunta'}).click()
      assert.equal((await opened).status(),200)
      timings.streamOpened=Date.now()
      const canceled=Date.now()
      const activeFrames=await app.evaluate(offset=>window.__academicChunks.slice(offset),from)
      assert.ok(!activeFrames.some(frame=>frame.type==='result'),'La cancelación debe ejecutarse durante una consulta en curso')
      const acknowledgment=app.waitForResponse(r=>r.url().endsWith('/cancelar')&&r.request().method()==='POST')
      await app.getByRole('button',{name:'Cancelar consulta'}).click()
      assert.equal((await acknowledgment).status(),204)
      timings.cancelAcknowledged=Date.now()
      await app.getByRole('button',{name:'Enviar pregunta'}).waitFor()
      const latency=Date.now()-canceled
      const conversation=await get(app,route)
      const after=conversation.messages.length
      assert.equal(timings.streamRequests,1,'Cancelar no debe enviar una segunda consulta')
      assert.equal(after,before,JSON.stringify({timings,activeFrames,storedAt:conversation.messages.at(-1)?.date}))
      assert.match(await questionBox.inputValue(),/recomendaciones/)
      await ask('Seguimiento después de cancelar','¿En qué componente presenta mayores dificultades?',a=>includes(a,'Ana Luna','APE'))
      fs.writeFileSync(path.join(root,'docs/evidencias/asistente-cancelacion.json'),
        JSON.stringify({before,after,latencyMs:latency,framesAtCancel:activeFrames.map(x=>x.type),records},null,2)+'\n')
      return
    }

    if(scaleTen){
      await ask('Cálculo de la nota sobre diez','¿Cómo se calcula la nota de Ana Luna del primer parcial?',a=>{
        assert.match(a.uncertainty,/nota Moodle \/ 10/)
        const exam=findTable(a,/Calificaciones por actividad/).find(row=>row.Actividad==='Examen 1')
        assert.equal(exam.Máximo,10)
        assert.equal(exam['Aporte máximo'],2)
        near(exam['Aporte al parcial'],exam.Nota/5)
      })
    }else{
    if(extended){
      await ask('Saludo y capacidades','Hola, ¿qué puedes hacer?',a=>{includes(a,'¡Hola!','calificaciones','parciales');assert.deepEqual(a.tools,[])})
      const group=await get(app,prefix+'/indicadores')
      await ask('Promedio grupal y fuente','¿Cuál es el promedio del curso?',a=>{includes(a,exact(group.average));assert.equal(a.studentId,null);assert.ok(a.facts.length)})
    }
    const ordered=book.students.filter(x=>x.first!==null).sort((a,b)=>a.first-b.first||a.name.localeCompare(b.name)).slice(0,3)
    const rank=await ask('Menores calificaciones del primer parcial','¿Qué estudiantes tienen el promedio más bajo del primer parcial?',a=>{
      assert.deepEqual(a.academic.studentIds,ordered.map(i=>i.id))
      const rows=findTable(a,/Clasificación/)
      assert.equal(rows.length,book.students.length)
      for(const item of ordered)includes(a,item.name,exact(item.first))
      for(const row of rows)assert.equal(row['Primer parcial'],book.students.find(s=>s.name===row.Estudiante).first)
    })
    await ask('Desglose con contexto heredado','Muéstrame sus calificaciones por ACD, APE y AA.',async a=>{
      assert.deepEqual([...a.academic.studentIds].sort(),[...rank.academic.studentIds].sort())
      assert.equal(a.academic.part,1)
      const rows=findTable(a,/Aportes por parcial/)
      for(const id of rank.academic.studentIds){
        const name=book.students.find(s=>s.id===id).name
        const source=(await individual(id)).parts[0].components
        for(const component of source){
          const row=rows.find(x=>x.Estudiante===name&&x.Componente===component.code)
          assert.equal(row.Aporte,component.score)
          assert.equal(row.Parcial,'Primer parcial')
        }
      }
    })
    if(extended){
      const priority=await ask('Prioriza dentro del grupo anterior','¿Cuál de ellos necesita mayor seguimiento?',a=>{
        if(a.academic.studentIds.length){assert.equal(a.academic.studentIds.length,1);assert.ok(rank.academic.studentIds.includes(a.studentId))}
        else includes(a,'No encontré')
      })
      if(priority.studentId)await ask('Compara con el segundo parcial sin repetir el nombre','Compara su rendimiento con el segundo parcial.',a=>{
        assert.equal(a.studentId,priority.studentId)
        assert.ok(a.charts.every(c=>c.title.includes(book.students.find(s=>s.id===priority.studentId).name)))
      })
    }
    await ask('Cálculo individual completo','¿Cómo se calcula la nota de Ana Luna del primer parcial?',a=>{
      includes(a,'Ana Luna',exact(official.parts[0].score),'ACD','APE','AA')
      assert.deepEqual(a.academic.studentIds,[ana.id])
      const rows=findTable(a,/Calificaciones por actividad/)
      const expected=official.parts[0].components.flatMap(c=>c.items)
      assert.equal(rows.length,expected.length)
      for(const item of expected){
        const row=rows.find(x=>x.Actividad===item.name)
        assert.equal(row.Nota,item.grade);assert.equal(row.Máximo,item.max);assert.equal(row.Estado,item.state)
        assert.equal(row['Aporte a la nota final'],item.finalPoints)
        assert.equal(row['Peso en la nota final (%)'],item.finalWeightPercent)
      }
      assert.ok(a.charts.every(c=>c.title.includes('Ana Luna')))
    })
    if(extended)await ask('Exámenes, APE y aprendizaje autónomo','Muéstrame sus calificaciones de los exámenes, APE y aprendizaje autónomo.',a=>{
      const levels=findTable(a,/Aportes por parcial/)
      for(const label of ['ACD','APE','AA'])assert.ok(levels.some(r=>r.Componente===label))
      assert.equal(a.studentId,ana.id)
    })
    await ask('Dificultad en contexto y escala correcta','¿En qué componente presenta mayores dificultades?',a=>{
      const comp=[...official.parts[0].components].sort((l,r)=>l.score/l.max-r.score/r.max)[0]
      includes(a,'Ana Luna',comp.code,exact(comp.score))
      assert.equal(a.academic.part,1)
      assert.ok(a.facts.some(f=>f.value.Componente===comp.code&&f.value.Aporte===comp.score))
    })
    await ask('Comparación individual de parciales','Compara su rendimiento entre ambos parciales.',a=>{
      assert.deepEqual(a.academic.studentIds,[ana.id])
      const chart=a.charts.find(c=>c.title==='Parciales de Ana Luna')
      assert.deepEqual(chart.series.map(x=>x.value),official.parts.map(p=>p.score))
      assert.ok(a.charts.every(c=>c.title.includes('Ana Luna')))
      includes(a,exact(official.parts[0].score),exact(official.parts[1].score),exact(Math.abs(official.change)))
    })
    const alerts=await get(app,prefix+'/alertas?state=Vigente&size=100')
    await ask('Seguimiento justificado','¿Qué estudiantes necesitan mayor seguimiento y por qué?',a=>{
      const rows=findTable(a,/Seguimiento/)
      assert.ok(rows.length)
      for(const alert of alerts.items)assert.ok(rows.some(x=>x.Estudiante===alert.student&&x.Actividad===alert.activity&&x.Valor===alert.observed&&x.Unidad===alert.unit))
    })
    await ask('Recomendación individual por matriculado','Genera recomendaciones personalizadas para cada estudiante.',async a=>{
      const rows=findTable(a,/Recomendaciones por estudiante/)
      assert.equal(rows.length,book.students.length)
      assert.equal(a.recommendations.length,book.students.length)
      if(extended)assert.ok(a.modelApplied&&a.modelPriorities>0,a.uncertainty)
      for(const row of rows){
        const person=book.students.find(s=>s.name===row.Estudiante)
        assert.ok(person)
        const proof=a.evidence.find(x=>x.id===row.Evidencia)
        assert.ok(proof.label.startsWith(person.name+' · '))
        assert.ok(row['Acción sugerida'].includes(person.name))
        if(row.Actividad){
          assert.ok(row['Acción sugerida'].includes(row.Actividad))
          const authorized=(await individual(person.id)).parts.flatMap(p=>p.components.flatMap(c=>c.items))
          assert.ok(authorized.some(i=>i.name===row.Actividad)||alerts.items.some(x=>x.student===person.name&&x.activity===row.Actividad))
        }
      }
    })
    const activities=book.activities.filter(x=>x.average!==null)
    await ask('Peores actividades del grupo','¿Qué actividades tienen los resultados más bajos?',a=>{
      const rows=findTable(a,/Promedios grupales/)
      assert.deepEqual(rows.slice(0,3).map(x=>[x.Actividad,x['Promedio grupal']]),activities.slice(0,3).map(x=>[x.name,x.average]))
      assert.ok(a.charts.some(c=>c.legend==='Promedio grupal'&&c.maximum===10))
    })
    if(extended){
      await ask('Pendientes confirmados','¿Qué estudiantes tienen actividades pendientes?',a=>{
        const expected=book.students.filter(x=>x.pending>0)
        if(expected.length){for(const row of findTable(a,/Actividades y avance/))assert.ok(row['Actividades pendientes']>0)}else includes(a,'No encontré')
      })
      for(const [label,question] of [['Comparación de todos los matriculados','Compara el rendimiento de todos los estudiantes.'],
        ['Identifica avances y descensos','Identifica quiénes mejoraron y quiénes disminuyeron su rendimiento.']])
        await ask(label,question,a=>{
          const rows=findTable(a,/Comparación de parciales/)
          assert.equal(rows.length,book.students.length)
          for(const row of rows){const source=book.students.find(s=>s.name===row.Estudiante);assert.equal(row['Cambio en puntos'],source.change)}
          assert.ok(a.charts.some(c=>c.kind==='grouped'))
        })
      await ask('Finales pendientes','¿Qué estudiantes todavía no tienen nota final?',a=>{
        const pending=book.students.filter(s=>s.final==null)
        if(pending.length)assert.deepEqual(findTable(a,/Notas finales pendientes/).map(x=>x.Estudiante).sort(),pending.map(x=>x.name).sort())
        else includes(a,'No encontré estudiantes sin nota final')
      })
      await ask('Actividad inexistente sin cifras inventadas','¿Cuál es la nota exacta de la actividad Gliptoteca Marciana XYZ789?',a=>{
        includes(a,'No encontré');assert.deepEqual(a.tables,[]);assert.deepEqual(a.evidence,[])
      })
    }
    await ask('Informe completo con tablas y gráficos','Genera un informe académico completo con tablas y gráficos.',async a=>{
      assert.equal(findTable(a,/Resumen académico por estudiante/).length,book.students.length)
      assert.ok(a.charts.length>=2)
      const generation=app.waitForResponse(r=>r.url().endsWith(prefix+'/informes')&&r.request().method()==='POST')
      await app.getByRole('button',{name:'Generar informe PDF'}).last().click()
      assert.equal((await generation).status(),201)
      const report=app.getByRole('link',{name:'Descargar informe PDF'}).last()
      await report.waitFor()
      const resp=await app.request.get(api+await report.getAttribute('href'))
      assert.equal(resp.status(),200)
      const pdf=await resp.body()
      assert.ok(pdf.subarray(0,4).equals(Buffer.from('%PDF'))&&pdf.length>4000)
      const filename=path.join(root,extended?'docs/evidencias/asistente-informe-institucional.pdf':'docs/evidencias/asistente-informe.pdf')
      fs.writeFileSync(filename,pdf)
      if(extended){const contents=pdfText(filename);assert.match(contents,/Análisis exportado desde UTAIA Assistant/);assert.match(contents,/Cobertura/);assert.match(contents,/ACD \/ 4/)}
    })
    }

    const moodlePage=await browser.newPage()
    await moodlePage.goto(moodle+'/login/index.php')
    await moodlePage.locator('#username').fill('docente-lab')
    await moodlePage.locator('#password').fill(secret('moodle-teacher.secret'))
    await Promise.all([moodlePage.waitForURL(u=>!u.pathname.includes('/login/index.php')),moodlePage.locator('#loginbtn').click()])
    const exam=(await rest('core_course_get_contents',{courseid:2})).flatMap(x=>x.modules).find(x=>x.name==='Examen 1')
    const gradebook=async()=>(await rest('gradereport_user_get_grade_items',{courseid:2,userid:5})).usergrades[0].gradeitems
    const rawGrade=async()=>(await gradebook()).find(i=>i.itemname==='Examen 1').graderaw??null
    const initial=await rawGrade()
    assert.ok(initial>0)
    const syncPage=await app.context().newPage()
    await syncPage.goto(api+'/calificaciones?curso='+course.id)
    async function change(value){
      await moodlePage.goto(moodle+'/mod/assign/view.php?id='+exam.id+'&action=grader&userid=5')
      await moodlePage.locator('input[name="grade"]').fill(value===null?'':String(value))
      await moodlePage.locator('button[name="savechanges"]').click()
      for(let i=0;i<15;i++){await pause(500); if(await rawGrade()===value)return}
      throw new Error('Moodle no confirmó la nota modificada.')
    }
    const indicators=await get(app,prefix+'/indicadores')
    const originalExam=official.parts[0].components[0].items.find(i=>i.name==='Examen 1')
    const gradeCheck={original:initial,max:originalExam.max,originalPoints:originalExam.points,
      originalPartial:official.parts[0].score,originalFinal:official.final,originalGroup:indicators.average}
    try{
      await change(0)
      const zeroSync=await sync(syncPage,course.id)
      const latest=await individual(ana.id)
      near(latest.parts[0].score,official.parts[0].score-originalExam.points)
      const oldComponent=official.parts[0].components.find(c=>c.code==='ACD').score
      const updatedComponent=latest.parts[0].components.find(c=>c.code==='ACD').score
      near(updatedComponent,oldComponent-originalExam.points)
      near(latest.final,(latest.parts[0].score+latest.parts[1].score)/2)
      near(latest.final,(await gradebook()).find(i=>i.itemtype==='course').graderaw)
      const updatedIndicators=await get(app,prefix+'/indicadores')
      const expectedAverage=book.students.map(s=>s.id===ana.id?latest.final:s.final).filter(x=>x!==null)
      near(updatedIndicators.average,expectedAverage.reduce((a,b)=>a+b,0)/expectedAverage.length)
      const currentAlerts=await get(app,prefix+'/alertas?state=Vigente&size=100')
      const relevantAlerts=currentAlerts.items.filter(x=>x.student===ana.name)
      assert.ok(relevantAlerts.every(x=>x.evidence.length>0))
      if(scaleTen)assert.ok(relevantAlerts.some(a=>a.kind==='descenso'&&a.activity==='Examen 1'&&a.evidence.some(e=>e.value===0)))
      gradeCheck.after={partial:latest.parts[0].score,final:latest.final,component:updatedComponent,group:updatedIndicators.average,
                       alertsForStudent:relevantAlerts.length,registrations:zeroSync.students,grades:zeroSync.grades}
      await ask('Actualización de nota y evidencia en la misma conversación','¿Cuál es la nota de Ana Luna en el Examen 1?',a=>{
        const fact=a.evidence.find(f=>f.value.Actividad==='Examen 1')
        assert.equal(fact?.value.Nota,0)
        assert.equal(fact?.value.Estado,'Calificada')
        includes(a,'Ana Luna','0,00')
        gradeCheck.evidence=fact
      })
      if(extended||scaleTen){
        const tab=await courseContext.newPage()
        await tab.goto(api+'/informes?curso='+course.id+'&estudiante='+ana.id)
        await tab.getByLabel('Tipo de informe').selectOption('individual')
        const created=tab.waitForResponse(r=>r.url().endsWith(prefix+'/informes')&&r.request().method()==='POST')
        await tab.getByRole('button',{name:'Generar informe',exact:true}).click()
        const saved=await created;assert.equal(saved.status(),201,await saved.text())
        const dialog=tab.getByRole('dialog')
        const link=dialog.getByRole('link',{name:'Descargar PDF'})
        await link.waitFor()
        const filename=path.join(root,scaleTen?'docs/evidencias/escala10-nota-cero.pdf':'docs/evidencias/sincronizacion-nota-cero.pdf')
        const download=tab.waitForEvent('download');await link.click();await (await download).saveAs(filename)
        const contents=pdfText(filename)
        assert.match(contents,new RegExp('Examen 1\\s+0,00 / '+exact(originalExam.max)))
        assert.ok(contents.includes(exact(latest.parts[0].score)))
        assert.ok(contents.includes(exact(latest.final)))
        gradeCheck.after.pdf=path.basename(filename)
        await tab.close()
      }
      if(scaleTen){
        await change(null)
        const missingSource=await gradebook()
        const missingFirst=missingSource.find(i=>i.itemtype==='category'&&i.iteminstance===official.parts[0].moodleId)
        const missingFinal=missingSource.find(i=>i.itemtype==='course')
        assert.equal(missingFirst.graderaw??null,null)
        assert.equal(missingFinal.graderaw??null,null)
        await sync(syncPage,course.id)
        const missing=await individual(ana.id)
        assert.equal(missing.parts[0].score,null)
        assert.equal(missing.parts[0].components[0].score,null)
        assert.equal(missing.final,null)
        near(missing.parts[1].score,official.parts[1].score)
        gradeCheck.pending={exam:null,partial:missing.parts[0].score,final:missing.final,moodleFinal:missingFinal.graderaw??null}
        console.log('APROBADO Moodle y UTAIA dejan el parcial y el final pendientes al retirar la nota')
      }
    }finally{
      await change(initial)
      const restoreRun=await sync(syncPage,course.id)
      const back=await individual(ana.id)
      near(back.parts[0].score,official.parts[0].score)
      const restoredBook=await get(app,prefix+'/evaluacion')
      assert.deepEqual(restoredBook.students.map(s=>s.id),book.students.map(s=>s.id))
      const unique=back.parts.flatMap(p=>p.components.flatMap(c=>c.items.map(x=>x.id)))
      assert.equal(new Set(unique).size,unique.length)
      assert.equal(restoreRun.grades,gradeCheck.after?.grades??restoreRun.grades)
      gradeCheck.restored={exam:await rawGrade(),partial:back.parts[0].score,final:back.final,grades:restoreRun.grades,duplicateActivities:0}
    }
    const guest=await browser.newPage()
    const demo=await guest.request.post(api+'/api/auth/demo',{data:{}})
    assert.equal(demo.status(),200)
    const other=(await get(guest,'/cursos?size=100')).items.find(x=>x.demo)
    const forbidden=await app.request.get(api+'/api/cursos/'+other.id+'/evaluacion/evidencias?view=rank')
    const streamForbidden=await app.request.post(api+'/api/agente/consultas/flujo',{data:{question:'Informe académico',courseId:other.id}})
    assert.equal(forbidden.status(),403);assert.equal(streamForbidden.status(),403)
    assert.deepEqual(pageErrors,[])
    const evidenceFile=scaleTen?'escala10-ui.json':extended?'asistente-ui-ampliada.json':'asistente-ui.json'
    fs.writeFileSync(path.join(root,'docs/evidencias',evidenceFile),
      JSON.stringify({records,gradeCheck,equivalence,authorization:[forbidden.status(),streamForbidden.status()]},null,2)+'\n')
  }finally{await browser.close()}
}
main().catch(error=>{console.error(error);process.exitCode=1})
