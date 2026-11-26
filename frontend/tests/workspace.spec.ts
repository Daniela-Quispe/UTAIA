import { test, expect } from '@playwright/test'
import path from 'node:path'

const output=process.env.UTAIA_EVIDENCE_DIR
test('visita, sesión, navegación y pantallas principales',async({page})=>{
  const errors:string[]=[]
  page.on('pageerror',e=>errors.push(e.message))
  await page.goto('/')
  await expect(page.getByRole('heading',{name:'Transformando datos en oportunidades de aprendizaje.'})).toBeVisible()
  if(output)await page.screenshot({path:path.join(output,'bienvenida.png'),fullPage:true})
  await page.getByRole('link',{name:'Ingresar a UTAIA'}).click()
  await expect(page.getByRole('heading',{name:'Iniciar sesión'})).toBeVisible()
  await page.getByRole('button',{name:'Explorar como docente'}).click()
  await page.getByRole('navigation').getByRole('link',{name:'Vista general',exact:true}).click()
  await expect(page.getByRole('heading',{name:'Vista general'})).toBeVisible()
  await expect(page.getByText('Estudiantes con calificación disponible',{exact:false}).or(page.getByText(/con calificación disponible/))).toBeVisible()
  if(output)await page.screenshot({path:path.join(output,'dashboard-desktop.png'),fullPage:true})
  for(const [label,heading] of [
    ['Mis cursos','Mis cursos'], ['Estudiantes','Estudiantes'], ['Calificaciones','Calificaciones'],
    ['Actividades','Actividades'], ['Analítica grupal','Analítica grupal'], ['Alertas académicas','Alertas académicas'],
    ['UTAIA Assistant','UTAIA Assistant'], ['Recomendaciones','Recomendaciones'], ['Informes','Informes'], ['Ayuda y recursos','Ayuda y recursos']
  ]){
    await page.getByRole('link',{name:label,exact:true}).first().click()
    await expect(page.getByRole('heading',{name:heading,exact:true}).first()).toBeVisible()
    await expect(page.getByText('No se pudo procesar la solicitud.')).toHaveCount(0)
  }
  expect(errors).toEqual([])
})
test('seguimiento, búsqueda, informe y escritura autorizada',async({page})=>{
  await page.goto('/login')
  await page.getByRole('button',{name:'Explorar como docente'}).click()
  await page.getByRole('navigation').getByRole('link',{name:'Estudiantes',exact:true}).click()
  await page.getByRole('combobox',{name:'Curso activo'}).selectOption({label:'Metodologías Ágiles · Julio – diciembre 2026'})
  await page.getByRole('textbox',{name:'Buscar estudiante'}).fill('Lucía')
  const profile=page.getByRole('link',{name:'Ver perfil'})
  await expect(profile).toHaveCount(1)
  await profile.click()
  await expect(page.getByRole('heading',{name:'Lucía Herrera'})).toBeVisible()
  await expect(page.getByRole('heading',{name:'Historial de actividades'})).toBeVisible()
  await page.getByRole('link',{name:'Informe',exact:true}).click()
  await page.getByRole('button',{name:'Generar informe'}).click()
  await expect(page.getByRole('dialog').getByRole('heading',{name:'Informe individual · Lucía Herrera'})).toBeVisible()
  const download=page.waitForEvent('download')
  await page.getByRole('link',{name:'Descargar PDF'}).click()
  expect((await download).suggestedFilename()).toMatch(/\.pdf$/)
})
test('composición de dashboard a cinco resoluciones',async({page})=>{
  await page.goto('/login')
  await page.getByRole('button',{name:'Explorar como docente'}).click()
  await page.getByRole('navigation').getByRole('link',{name:'Vista general',exact:true}).click()
  await expect(page.getByRole('heading',{name:'Vista general'})).toBeVisible()
  await expect(page.getByText(/con calificación disponible/)).toBeVisible()
  for(const [width,height] of [[1920,1080],[1440,900],[1366,768],[768,1024],[390,844]]){
    await page.setViewportSize({width,height})
    await expect.poll(()=>page.evaluate(()=>document.documentElement.scrollWidth)).toBeLessThanOrEqual(width)
    if(output)await page.screenshot({path:path.join(output,'vista-'+width+'.png'),fullPage:true})
  }
  await page.getByRole('button',{name:'Abrir menú'}).click()
  await page.getByRole('navigation').getByRole('link',{name:'Estudiantes',exact:true}).click()
  await expect(page.getByRole('heading',{name:'Estudiantes',exact:true})).toBeVisible()
})
