const fs=require('node:fs')
const path=require('node:path')
const assert=require('node:assert/strict')
const {execFileSync}=require('node:child_process')
const root=path.resolve(__dirname,'..')
process.env.PLAYWRIGHT_BROWSERS_PATH??=path.join(root,'.runtime/browsers')
const {chromium}=require(path.join(root,'frontend/node_modules/playwright'))
const origin='http://127.0.0.1:5189'
const expected={curso:'Resumen ejecutivo',individual:'Ponderación de actividades',primer:'Calificaciones · Primer parcial',
  segundo:'Calificaciones · Segundo parcial',comparativo:'Comparación de promedios por parcial',calificaciones:'Notas finales',
  progreso:'Actividades y avance',alertas:'Alertas vigentes',recomendaciones:'Recomendaciones pedagógicas',integral:'Conclusiones y metodología'}
const samples=new Set(['individual','comparativo','alertas','integral'])
const resume=process.argv.includes('--reanudar')
const refresh=process.argv.includes('--actualizar')
async function get(page,endpoint){
  const response=await page.request.get(origin+'/api'+endpoint)
  assert.equal(response.status(),200,await response.text());return response.json()
}
function readPdf(file){
  return JSON.parse(execFileSync('python',['-c','import sys,json; from pypdf import PdfReader; pages=PdfReader(sys.argv[1]).pages; print(json.dumps({"text":[p.extract_text() for p in pages],"images":sum(len(p.images) for p in pages)},ensure_ascii=False))',file],
    {encoding:'utf8',env:{...process.env,PYTHONIOENCODING:'utf-8'}}))
}
async function main(){
  const browser=await chromium.launch()
  const evidence=path.join(root,'docs/evidencias')
  const output=path.join(root,'.runtime/informes-ui')
  fs.mkdirSync(output,{recursive:true})
  const rows=[]
  try{
    const context=await browser.newContext({viewport:{width:1440,height:900},acceptDownloads:true})
    const teacher=await context.newPage()
    const errors=[]
    teacher.on('pageerror',error=>errors.push(error.message))
    await teacher.goto(origin+'/login')
    await teacher.getByLabel('Correo electrónico').fill('docente-lab@utaia.demo')
    await teacher.getByLabel('Contraseña').fill(fs.readFileSync(path.join(root,'.runtime/utaia-teacher.secret'),'utf8').trim())
    await Promise.all([teacher.waitForURL('**/cursos'),teacher.getByRole('button',{name:'Ingresar',exact:true}).click()])
    const courses=(await get(teacher,'/cursos?size=100')).items
    const course=courses.find(c=>c.code==='LAB-AGIL')
    assert.ok(course)
    const source=await get(teacher,`/cursos/${course.id}/evaluacion`)
    const person=source.students.find(s=>s.name==='Ana Luna')
    const alerts=await get(teacher,`/cursos/${course.id}/alertas?size=100`)
    await teacher.goto(origin+'/informes?curso='+course.id)
    await teacher.getByRole('heading',{name:'Configurar informe'}).waitFor()
    async function verifyPdf(page,type,saved,dest,options={},ms=null){
      const data=(await get(page,`/informes/${saved.id}`)).payload
      assert.equal(data.edition.type,type)
      assert.equal(data.edition.charts,options.charts!==false)
      const pdf=readPdf(dest), pages=pdf.text,content=pages.join('\n')
      assert.ok(pages.every((p,i)=>p.includes('Página '+(i+1))&&p.includes('UNIVERSIDAD TÉCNICA DE AMBATO')&&p.length>150))
      assert.match(content,/Referencia:/)
      if(refresh&&data.edition.charts){
        for(const section of data.edition.sections.filter(s=>s.graph?.values.length)){
          assert.ok(pages.some(p=>p.replace(/\s+/g,' ').includes(section.title)&&p.includes('Escala:')),`El gráfico debe compartir página con ${section.title}`)
        }
      }
      if(!options.extra)assert.ok(content.includes(expected[type]),expected[type])
      if(samples.has(type)&&!options.extra)fs.copyFileSync(dest,path.join(evidence,'informe-'+type+'-institucional.pdf'))
      rows.push({type,variant:options.extra??null,subject:data.student??null,students:data.metrics.students,
        available:data.metrics.graded,pages:pages.length,images:pdf.images,bytes:fs.statSync(dest).size,ms})
      console.log('APROBADO '+type+' '+pages.length+' páginas')
      return {content,data,saved,images:pdf.images}
    }
    async function restoreDownload(page,type,courseId,options={}){
      const dest=path.join(output,(options.extra??type)+'.pdf')
      const reference=readPdf(dest).text[0].match(/Referencia: ([\dA-F]{8})/i)?.[1].toLowerCase()
      const history=await get(page,`/cursos/${courseId}/informes?size=100`)
      const report=history.items.find(r=>r.id.startsWith(reference))
      assert.ok(report,'El PDF guardado debe corresponder al historial autorizado')
      if(refresh){
        const response=await page.request.get(`${origin}/api/informes/${report.id}/descarga`)
        assert.equal(response.status(),200)
        fs.writeFileSync(dest,await response.body())
      }
      return verifyPdf(page,type,report,dest,options)
    }
    async function produce(page,type,student,options={}){
      await page.getByLabel('Tipo de informe').selectOption(type)
      await page.getByLabel('Estudiante',{exact:true}).selectOption(student?String(student.id):'')
      await page.getByLabel('Solicitar recomendaciones con IA').setChecked(!!options.ai)
      await page.getByLabel('Incluir gráficos').setChecked(options.charts!==false)
      if(student&&options.photo)await page.getByLabel('Incluir fotografía autorizada').check()
      if(options.custom){
        await page.getByLabel('Elegir secciones').check()
        await page.getByLabel('Calificaciones',{exact:true}).uncheck()
      }
      const from=Date.now(), created=page.waitForResponse(r=>/\/cursos\/\d+\/informes$/.test(r.url())&&r.request().method()==='POST',{timeout:120000})
      await page.getByRole('button',{name:'Generar informe',exact:true}).click()
      const response=await created
      assert.equal(response.status(),201,await response.text())
      const saved=await response.json(), preview=page.getByRole('dialog')
      await preview.getByText('Cobertura',{exact:true}).first().waitFor()
      const download=page.waitForEvent('download')
      await preview.getByRole('link',{name:'Descargar PDF'}).click()
      const dest=path.join(output,(options.extra??type)+'.pdf')
      await (await download).saveAs(dest)
      await preview.getByRole('button',{name:'Cerrar',exact:true}).click()
      return verifyPdf(page,type,saved,dest,options,Date.now()-from)
    }
    let integral
    for(const type of Object.keys(expected)){
      const recompute=refresh&&(type==='primer'||type==='segundo')
      const result=resume&&!recompute?await restoreDownload(teacher,type,course.id):
        await produce(teacher,type,type==='individual'?person:null,{ai:type==='integral',photo:type==='individual'})
      if(type==='integral')integral=result
      if(type==='primer'||type==='segundo'){
        const part=type==='primer'?1:2
        assert.equal(result.data.edition.part,part)
        assert.ok(!result.data.edition.sections.some(s=>s.title.includes(part===1?'Calificaciones · Segundo parcial':'Calificaciones · Primer parcial')))
        if(recompute){
          const coverage=result.data.edition.indicators.find(i=>i.label==='Progreso registrado')?.coverage
          assert.match(coverage,/\d+ de 36 registros/)
        }
      }
      if(type==='individual'){
        assert.ok(result.content.includes(person.name)&&result.content.includes('Examen 1'))
        assert.ok(result.content.includes(person.final.toFixed(2).replace('.',',')))
        assert.ok(result.data.edition.sections.some(s=>s.table?.headers.includes('Peso')))
        const photo=await teacher.request.get(`${origin}/api/cursos/${course.id}/estudiantes/${person.id}/foto`)
        if(photo.ok()&&/image\/(png|jpeg)/.test(photo.headers()['content-type']))assert.ok(result.images>0)
      }
      if(type==='alertas'){
        const table=result.data.edition.sections.find(s=>s.title==='Alertas vigentes').table
        for(const a of alerts.items.filter(a=>a.state==='Vigente'))assert.ok(table.rows.some(r=>r[0].includes(a.student)&&r[0].includes(a.rule)&&r[1].includes(a.unit)))
      }
    }
    const recommendations=integral.data.edition.sections.find(s=>s.code==='recomendaciones')
    assert.equal(recommendations.table.rows.filter(r=>r[2]==='Propuesta por revisar').length,source.students.length)
    for(const s of source.students)assert.ok(recommendations.table.rows.some(r=>r[0].includes(s.name)&&r[1].includes(s.name)))
    assert.match(recommendations.notes[0],/Qwen3 priorizó [1-9]/)
    await teacher.setViewportSize({width:390,height:844})
    const alternate=courses.find(c=>c.code==='LAB-ARQ')
    await teacher.goto(origin+'/informes?curso='+alternate.id)
    const mobile=resume?await restoreDownload(teacher,'integral',alternate.id,{charts:false,extra:'movil-parcial'}):
      await produce(teacher,'integral',null,{charts:false,custom:true,extra:'movil-parcial'})
    assert.ok(!mobile.data.edition.sections.some(s=>s.code==='calificaciones'))
    assert.equal(await teacher.evaluate(()=>document.documentElement.scrollWidth<=innerWidth),true)
    const outsider=await browser.newPage()
    const password=fs.readFileSync(path.join(root,'.runtime/setup.env'),'utf8').match(/^UTAIA_DEMO_PASSWORD=(.+)$/m)?.[1].trim()
    assert.ok(password,'La contraseña del laboratorio debe estar configurada')
    const session=await outsider.request.post(origin+'/api/auth/login',{data:{email:'docente-b@utaia.demo',password}})
    assert.equal(session.status(),200)
    assert.ok(!(await get(outsider,'/cursos?size=100')).items.some(c=>c.id===course.id))
    const forbidden=[]
    for(const endpoint of [`/informes/${integral.saved.id}`,`/informes/${integral.saved.id}/descarga`]){
      const r=await outsider.request.get(origin+'/api'+endpoint)
      assert.equal(r.status(),403);forbidden.push(r.status())
    }
    const guestContext=await browser.newContext({acceptDownloads:true})
    const guest=await guestContext.newPage()
    await guest.goto(origin+'/login')
    await Promise.all([guest.waitForURL('**/inicio'),guest.getByRole('button',{name:'Explorar como docente'}).click()])
    const demos=(await get(guest,'/cursos?size=100')).items.filter(c=>c.demo)
    const big=demos.find(c=>c.code==='ISW-401'&&c.period.startsWith('Julio'))
    await guest.goto(origin+'/informes?curso='+big.id)
    const incomplete=resume&&fs.existsSync(path.join(output,'curso-demo.pdf'))?await restoreDownload(guest,'calificaciones',big.id,{charts:false,extra:'curso-demo'}):
      await produce(guest,'calificaciones',null,{charts:false,extra:'curso-demo'})
    assert.ok(incomplete.data.metrics.students>source.students.length)
    assert.ok(incomplete.data.metrics.graded<incomplete.data.metrics.students)
    const empty=demos.find(c=>c.code==='ISW-DEMO-PARCIAL')
    await guest.goto(origin+'/informes?curso='+empty.id)
    const noGrades=resume&&fs.existsSync(path.join(output,'curso-sin-datos.pdf'))?await restoreDownload(guest,'integral',empty.id,{charts:false,extra:'curso-sin-datos'}):
      await produce(guest,'integral',null,{charts:false,extra:'curso-sin-datos'})
    assert.equal(noGrades.data.metrics.graded,0)
    assert.ok(noGrades.data.data.partial)
    assert.deepEqual(errors,[])
    fs.writeFileSync(path.join(evidence,'informes-ui.json'),JSON.stringify({rows,forbidden,model:recommendations.notes[0]},null,2)+'\n')
    fs.copyFileSync(path.join(output,'curso-demo.pdf'),path.join(evidence,'informe-cobertura-incompleta.pdf'))
  }finally{await browser.close()}
}
main().catch(error=>{console.error(error);process.exitCode=1})
