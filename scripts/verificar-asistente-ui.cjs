const fs=require('node:fs')
const path=require('node:path')
const assert=require('node:assert/strict')
const root=path.resolve(__dirname,'..')
process.env.PLAYWRIGHT_BROWSERS_PATH??=path.join(root,'.runtime/browsers')
const {chromium}=require(path.join(root,'frontend/node_modules/playwright'))
const api='http://127.0.0.1:5189'
const moodle='http://127.0.0.1:8080'
const secret=file=>fs.readFileSync(path.join(root,'.runtime',file),'utf8').trim()
const records=[]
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
function findTable(answer,regexp){const table=answer.tables.find(t=>regexp.test(t.title));assert.ok(table,String(regexp));return table.rows}
function includes(answer,...terms){for(const term of terms)assert.ok(answer.answer.includes(term),answer.answer+' no incluye '+term)}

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
    const course=(await get(app,'/cursos?size=100')).items.find(c=>c.code==='LAB-AGIL')
    assert.ok(course)
    const prefix='/cursos/'+course.id
    const book=await get(app,prefix+'/evaluacion')
    const ana=book.students.find(s=>s.name==='Ana Luna')
    const individual=async id=>(await get(app,prefix+'/evaluacion?studentId='+id)).details
    const official=await individual(ana.id)
    await app.goto(api+'/asistente?curso='+course.id)
    await app.getByRole('heading',{name:'UTAIA Assistant',exact:true}).waitFor()
    const questionBox=app.getByRole('textbox',{name:'Pregunta para UTAIA Assistant'})
    async function ask(label,question,check){
      const start=Date.now(), from=await app.evaluate(()=>window.__academicChunks.length)
      await questionBox.fill(question)
      const fromNetwork=app.waitForResponse(r=>r.url().endsWith('/agente/consultas/flujo')&&r.request().method()==='POST',{timeout:10000})
      await app.getByRole('button',{name:'Enviar pregunta'}).click()
      const res=await fromNetwork
      assert.equal(res.status(),200)
      const frames=(await res.text()).trim().split('\n').map(JSON.parse)
      const result=frames.at(-1)
      assert.equal(result?.type,'result',JSON.stringify(frames))
      assert.ok(frames.some(x=>x.type==='delta'))
      assert.ok(frames.some(x=>x.type==='phase'))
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
      fs.writeFileSync(path.join(root,'docs/evidencias/asistente-informe.pdf'),pdf)
    })

    const moodlePage=await browser.newPage()
    await moodlePage.goto(moodle+'/login/index.php')
    await moodlePage.locator('#username').fill('docente-lab')
    await moodlePage.locator('#password').fill(secret('moodle-teacher.secret'))
    await Promise.all([moodlePage.waitForURL(u=>!u.pathname.includes('/login/index.php')),moodlePage.locator('#loginbtn').click()])
    const exam=(await rest('core_course_get_contents',{courseid:2})).flatMap(x=>x.modules).find(x=>x.name==='Examen 1')
    const rawGrade=async()=>(await rest('gradereport_user_get_grade_items',{courseid:2,userid:5})).usergrades[0].gradeitems.find(i=>i.itemname==='Examen 1').graderaw
    const initial=await rawGrade()
    assert.ok(initial>0)
    const syncPage=await app.context().newPage()
    await syncPage.goto(api+'/calificaciones?curso='+course.id)
    async function change(value){
      await moodlePage.goto(moodle+'/mod/assign/view.php?id='+exam.id+'&action=grader&userid=5')
      await moodlePage.locator('input[name="grade"]').fill(String(value))
      await moodlePage.locator('button[name="savechanges"]').click()
      for(let i=0;i<15;i++){await pause(500); if(await rawGrade()===value)return}
      throw new Error('Moodle no confirmó la nota modificada.')
    }
    async function sync(){
      const posted=syncPage.waitForResponse(r=>r.url().endsWith(prefix+'/sincronizar')&&r.request().method()==='POST')
      await syncPage.getByRole('button',{name:'Sincronizar con Moodle',exact:true}).click()
      const ack=await posted
      assert.equal(ack.status(),202)
      const run=await ack.json()
      for(let i=0;i<105;i++){
        const current=await get(app,prefix+'/sincronizaciones/'+run.id)
        if(current.finished){assert.equal(current.status,'Exitosa',JSON.stringify(current.errors));return}
        await pause(650)
      }
      throw new Error('La sincronización no terminó.')
    }
    const gradeCheck={original:initial,originalPartial:official.parts[0].score}
    try{
      await change(0)
      await sync()
      const latest=await individual(ana.id)
      near(latest.parts[0].score,official.parts[0].score-initial)
      gradeCheck.after={partial:latest.parts[0].score,final:latest.final}
      await ask('Actualización de nota y evidencia en la misma conversación','¿Cuál es la nota de Ana Luna en el Examen 1?',a=>{
        const fact=a.evidence.find(f=>f.value.Actividad==='Examen 1')
        assert.equal(fact?.value.Nota,0)
        assert.equal(fact?.value.Estado,'Calificada')
        includes(a,'Ana Luna','0,00')
        gradeCheck.evidence=fact
      })
    }finally{
      await change(initial)
      await sync()
      const back=await individual(ana.id)
      near(back.parts[0].score,official.parts[0].score)
      gradeCheck.restored={exam:await rawGrade(),partial:back.parts[0].score}
    }
    const guest=await browser.newPage()
    const demo=await guest.request.post(api+'/api/auth/demo',{data:{}})
    assert.equal(demo.status(),200)
    const other=(await get(guest,'/cursos?size=100')).items.find(x=>x.demo)
    const forbidden=await app.request.get(api+'/api/cursos/'+other.id+'/evaluacion/evidencias?view=rank')
    const streamForbidden=await app.request.post(api+'/api/agente/consultas/flujo',{data:{question:'Informe académico',courseId:other.id}})
    assert.equal(forbidden.status(),403);assert.equal(streamForbidden.status(),403)
    assert.deepEqual(pageErrors,[])
    fs.writeFileSync(path.join(root,'docs/evidencias/asistente-ui.json'),
      JSON.stringify({records,gradeCheck,authorization:[forbidden.status(),streamForbidden.status()]},null,2)+'\n')
  }finally{await browser.close()}
}
main().catch(error=>{console.error(error);process.exitCode=1})
