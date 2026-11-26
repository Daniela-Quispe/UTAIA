const fs = require('node:fs')
const path = require('node:path')
const assert = require('node:assert/strict')
const project = path.resolve(__dirname, '..')
process.env.PLAYWRIGHT_BROWSERS_PATH ??= path.join(project, '.runtime/browsers')
const { chromium } = require(path.join(project, 'frontend/node_modules/playwright'))
const physical = (name) => fs.readFileSync(path.join(project, '.runtime', name), 'utf8').trim()
const lms = 'http://127.0.0.1:8080'
const base = 'http://127.0.0.1:5189'
const pause = ms => new Promise(resolve => setTimeout(resolve, ms))
async function moodle(method, params = {}) {
  const response = await fetch(lms + '/webservice/rest/server.php', {method:'POST',
    body:new URLSearchParams({wstoken:physical('moodle-token.secret'),wsfunction:method,moodlewsrestformat:'json',...params})})
  const result = await response.json()
  assert.equal(result.errorcode,undefined, 'Moodle rechazó la consulta de lectura')
  return result
}
async function gradebook() {
  const result=await moodle('gradereport_user_get_grade_items',{courseid:2,userid:5})
  return result.usergrades[0].gradeitems
}
async function check(response, expected=200) {
  assert.equal(response.status(),expected, await response.text())
  return response.json()
}
function near(actual, expected, tolerance=.012) {
  assert.ok(actual != null && Math.abs(actual-expected) <= tolerance, String(actual)+' != '+expected)
}
async function sync(page, course) {
  const pending=page.waitForResponse(r=>r.url().endsWith('/cursos/'+course+'/sincronizar') && r.request().method()==='POST')
  await page.getByRole('button',{name:'Sincronizar con Moodle',exact:true}).click()
  const queued=await check(await pending,202)
  for(let i=0;i<100;i++){
    const run=await check(await page.request.get(base+'/api/cursos/'+course+'/sincronizaciones/'+queued.id))
    if(run.finished){
      assert.equal(run.status,'Exitosa',JSON.stringify(run.errors))
      await page.getByRole('button',{name:'Sincronizar con Moodle',exact:true}).waitFor()
      return run
    }
    await pause(700)
  }
  throw new Error('La sincronización de prueba no terminó.')
}
async function main() {
  const browser=await chromium.launch()
  try {
    const moodlePage=await browser.newPage()
    const app=await browser.newPage()
    await moodlePage.goto(lms+'/login/index.php')
    await moodlePage.locator('#username').fill('docente-lab')
    await moodlePage.locator('#password').fill(physical('moodle-teacher.secret'))
    await Promise.all([moodlePage.waitForURL(url=>!url.pathname.includes('/login/index.php')),moodlePage.locator('#loginbtn').click()])
    await moodlePage.goto(lms+'/user/index.php?id=2')
    await moodlePage.getByText('Ana Luna',{exact:false}).first().waitFor()
    const contents=await moodle('core_course_get_contents',{courseid:2})
    const exam=contents.flatMap(x=>x.modules).find(x=>x.name==='Examen 1')
    assert.ok(exam)
    const original=await gradebook()
    const old=original.find(x=>x.itemname==='Examen 1').graderaw
    const official=original.find(x=>x.itemtype==='course').graderaw
    assert.ok(typeof old==='number' && old>0)
    assert.ok(typeof official==='number')
    async function setGrade(amount) {
      await moodlePage.goto(lms+'/mod/assign/view.php?id='+exam.id+'&action=grader&userid=5')
      const grade=moodlePage.locator('input[name="grade"]')
      await grade.fill(String(amount))
      await moodlePage.locator('button[name="savechanges"]').click()
      for(let attempt=0;attempt<12;attempt++){
        await pause(600)
        if((await gradebook()).find(x=>x.itemname==='Examen 1').graderaw===amount)return
      }
      throw new Error('Moodle no confirmó la nota guardada en la interfaz docente.')
    }
    await app.goto(base+'/login')
    await app.getByLabel('Correo electrónico').fill('docente-lab@utaia.demo')
    await app.getByLabel('Contraseña').fill(physical('utaia-teacher.secret'))
    await Promise.all([app.waitForURL('**/cursos'),app.getByRole('button',{name:'Ingresar',exact:true}).click()])
    const courses=await check(await app.request.get(base+'/api/cursos?size=100'))
    assert.equal(courses.total,2)
    const course=courses.items.find(x=>x.code==='LAB-AGIL')
    const evalRoute=base+'/api/cursos/'+course.id+'/evaluacion'
    const groupBefore=await check(await app.request.get(evalRoute))
    const student=groupBefore.students.find(x=>x.name==='Ana Luna')
    assert.equal(groupBefore.structured,true)
    const values=async()=>(await check(await app.request.get(evalRoute+'?studentId='+student.id))).details
    const first=await values()
    const examBefore=first.parts[0].components[0].items.find(x=>x.name==='Examen 1')
    assert.equal(examBefore.grade,old)
    const suffix=examBefore.max===10?'-escala10':''
    assert.deepEqual(first.parts.map(p=>[p.max,...p.components.map(x=>x.max)]),[[10,4,3,3],[10,4,3,3]])
    near(first.final,official)
    const alertsRoute=base+'/api/cursos/'+course.id+'/alertas?state=Vigente&size=100'
    const beforeAlerts=await check(await app.request.get(alertsRoute))
    await app.goto(base+'/calificaciones?curso='+course.id)
    await app.getByRole('heading',{name:'Libro de calificaciones'}).waitFor()
    const record={course:course.name,student:student.name,before:{exam:old,first:first.parts[0].score,final:first.final,
      groupFirst:groupBefore.group.first,alerts:beforeAlerts.total}}
    let mustRestore=false
    try {
      mustRestore=true
      await setGrade(0)
      const refreshed=await sync(app,course.id)
      const changed=await values()
      const changedGroup=await check(await app.request.get(evalRoute))
      const changedAlerts=await check(await app.request.get(alertsRoute))
      const gradeItem=changed.parts[0].components[0].items.find(x=>x.name==='Examen 1')
      assert.equal(gradeItem.grade,0)
      assert.equal(gradeItem.state,'Calificada')
      near(changed.parts[0].score, first.parts[0].score-examBefore.points)
      near(changed.parts[1].score, first.parts[1].score)
      near(changed.final, first.final-examBefore.points/2)
      near(changedGroup.group.first, groupBefore.group.first-examBefore.points/groupBefore.group.firstCount)
      assert.ok(changedAlerts.items.every(a=>a.unit && a.priority))
      const ranges=new Set(changedAlerts.items.map(a=>a.studentId+'|'+a.kind+'|'+a.activityId))
      assert.equal(ranges.size,changedAlerts.items.length)
      const decisionChanged=changedAlerts.items.some(a=>a.studentId===student.id && a.kind==='descenso' && a.activity==='Examen 1')
      const ask='¿Cuál fue la calificación de la estudiante en el Examen 1 del primer parcial?'
      let answer
      for(let attempt=0;attempt<32;attempt++){
        const resp=await app.request.post(base+'/api/agente/consultas',{timeout:125000,data:{question:ask,courseId:course.id,studentId:student.id}})
        if(resp.status()===429){await pause(1800);continue}
        answer=(await check(resp)).response
        break
      }
      assert.ok(answer)
      assert.ok(answer.evidence.some(x=>x.value?.Actividad==='Examen 1' && x.value.Nota===0))
      record.after={exam:gradeItem.grade,first:changed.parts[0].score,final:changed.final,
        groupFirst:changedGroup.group.first,alerts:changedAlerts.total,newDeclineEvidence:decisionChanged,
        syncMs:refreshed.durationMs,agentFacts:answer.evidence.filter(x=>x.value?.Actividad==='Examen 1'),agentAnswer:answer.answer}
      for(const sid of [student.id,null]) {
        const report=await check(await app.request.post(base+'/api/cursos/'+course.id+'/informes',{data:{studentId:sid}}),201)
        const response=await app.request.get(base+'/api/informes/'+report.id+'/descarga')
        assert.equal(response.status(),200)
        const pdf=await response.body()
        assert.ok(pdf.subarray(0,4).equals(Buffer.from('%PDF')))
        fs.writeFileSync(path.join(project,'docs/evidencias',(sid?'parciales-individual':'parciales-grupal')+suffix+'.pdf'),pdf)
      }
      const visitor=await browser.newPage()
      await check(await visitor.request.post(base+'/api/auth/demo',{data:{}}))
      const demoCourses=await check(await visitor.request.get(base+'/api/cursos?size=100'))
      const outside=demoCourses.items.find(c=>c.demo && c.id!==course.id)
      const outsideRoster=await check(await visitor.request.get(base+'/api/cursos/'+outside.id+'/estudiantes'))
      const stranger=outsideRoster.items[0].id
      const forbidden=[
        await app.request.get(base+'/api/cursos/'+outside.id),
        await app.request.get(base+'/api/cursos/'+outside.id+'/estudiantes'),
        await app.request.get(base+'/api/cursos/'+outside.id+'/estudiantes/'+stranger+'/foto'),
        await app.request.post(base+'/api/cursos/'+outside.id+'/sincronizar')
      ]
      assert.deepEqual(forbidden.map(r=>r.status()),[403,403,403,403])
      record.outOfScopeStatuses=forbidden.map(r=>r.status())
    } finally {
      if(mustRestore) {
        await setGrade(old)
        const restoredRun=await sync(app,course.id)
        const restored=await values()
        near(restored.final,first.final)
        near(restored.parts[0].score,first.parts[0].score)
        record.restored={exam:old,first:restored.parts[0].score,final:restored.final,syncMs:restoredRun.durationMs}
      }
    }
    const repeated=await sync(app,course.id)
    assert.equal(repeated.stage,'Toda la información está actualizada')
    record.unchangedSync={message:repeated.stage,newCourses:repeated.created}
    fs.writeFileSync(path.join(project,'docs/evidencias','parciales-e2e'+suffix+'.json'),JSON.stringify(record,null,2)+'\n')
    console.log(JSON.stringify(record))
  } finally {await browser.close()}
}
main().catch(error=>{console.error(error);process.exitCode=1})
