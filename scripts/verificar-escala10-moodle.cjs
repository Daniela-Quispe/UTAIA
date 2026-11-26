const assert = require('node:assert/strict')
const fs = require('node:fs')
const path = require('node:path')
const root = path.resolve(__dirname, '..')
const baseline = path.join(root, '.runtime/moodle-escala10-antes.json')
const target = path.join(root, 'docs/evidencias/escala10-moodle.json')
const token = fs.readFileSync(path.join(root, '.runtime/moodle-token.secret'), 'utf8').trim()
const near = (actual, expected) => assert.ok(typeof actual === 'number' && Math.abs(actual - expected) < .000021,
  `${actual} difiere de ${expected}`)
const call = async (wsfunction, params = {}) => {
  const r = await fetch('http://127.0.0.1:8080/webservice/rest/server.php', {method:'POST',
    body:new URLSearchParams({wsfunction,wstoken:token,moodlewsrestformat:'json',...params})})
  assert.ok(r.ok)
  const value = await r.json()
  assert.equal(value.errorcode, undefined, `La consulta ${wsfunction} fue rechazada`)
  return value
}
async function take() {
  const courses = await call('core_course_get_courses')
  const snapshot = []
  for (const code of ['LAB-AGIL', 'LAB-ARQ']) {
    const course = courses.find(c => c.shortname === code)
    assert.ok(course)
    const tree = await call('core_grades_get_grade_tree', {courseid:course.id})
    const {usergrades} = await call('gradereport_user_get_grade_items', {courseid:course.id,userid:0})
    assert.equal(usergrades.length, 6)
    snapshot.push({code,tree:typeof tree === 'string'?JSON.parse(tree):tree,
      grades:usergrades.map(x=>({id:x.userid, items:x.gradeitems.map(i=>({
        id:i.id, category:i.iteminstance, type:i.itemtype, title:i.itemname ?? '', min:i.grademin,max:i.grademax,
        score:i.graderaw??null,date:i.gradedategraded??null,weight:i.weightraw??null,
      }))}))})
  }
  return snapshot
}
async function main() {
  const snapshot = await take()
  if (process.argv.includes('--capturar')) {
    assert.ok(!fs.existsSync(baseline),'Ya existe un corte anterior a la migración')
    fs.writeFileSync(baseline, JSON.stringify(snapshot, null, 2)+'\n',{flag:'wx'})
    console.log('Corte previo guardado para ambos cursos.')
    return
  }
  const old = JSON.parse(fs.readFileSync(baseline, 'utf8'))
  const evidence = []
  for (const course of snapshot) {
    const previous = old.find(c=>c.code===course.code)
    assert.deepEqual(course.tree,previous.tree)
    const parts = course.tree.children.filter(x=>x.iscategory)
    assert.equal(parts.length,2)
    const stats={curso:course.code,actividades:new Set(),notasEquivalentes:0,ceroRegistrado:0,pendientes:0,
      fechasConservadas:0,parcialesCompletos:0,parcialesPendientes:0,finalesCompletas:0,finalesPendientes:0}
    for (const student of course.grades) {
      const before=previous.grades.find(s=>s.id===student.id)
      assert.deepEqual(student.items.map(i=>i.id).sort(),before.items.map(i=>i.id).sort())
      for (const item of student.items.filter(i=>i.type==='mod'||i.type==='manual')) {
        const original=before.items.find(i=>i.id===item.id)
        assert.equal(item.max,10)
        assert.equal(item.min,0)
        stats.actividades.add(item.id)
        if (original.score===null){assert.equal(item.score,null);stats.pendientes++;continue}
        near(item.score,10*(original.score-original.min)/(original.max-original.min))
        assert.equal(item.date,original.date)
        stats.notasEquivalentes++;stats.fechasConservadas++
        if(original.score===0){assert.equal(item.score,0);stats.ceroRegistrado++}
      }
      const partials=[]
      for(const part of parts){
        assert.equal(part.children.length,3)
        const partial=student.items.find(x=>x.type==='category'&&x.category===Number(part.id))
        assert.equal(partial.max,10)
        const scores=[]
        for (const category of part.children) {
          const total=student.items.find(i=>i.type==='category'&&i.category===Number(category.id))
          const component=category.name.match(/\b(ACD|APE)\b/)?.[1] ?? 'AA'
          assert.equal(total.max,component==='ACD'?4:3)
          const leaves=category.children.map(x=>student.items.find(i=>i.id===Number(x.id)))
          assert.ok(component==='ACD'?leaves.length===2:leaves.length===2||leaves.length===3)
          if (leaves.some(x=>x.score===null)) {
            assert.equal(total.score,null)
            scores.push(null)
            continue
          }
          near(leaves.reduce((s,x)=>s+x.weight,0),1)
          if(component==='ACD')leaves.forEach(x=>near(x.weight,.5))
          const expected=leaves.reduce((s,x)=>s+x.score/10*x.weight*total.max,0)
          near(total.score,expected)
          const former=before.items.find(x=>x.id===total.id)
          near(total.score,former.score)
          scores.push(total.score)
        }
        if (scores.includes(null)){assert.equal(partial.score,null);stats.parcialesPendientes++}
        else {near(partial.score,scores.reduce((a,b)=>a+b,0));stats.parcialesCompletos++}
        partials.push(partial.score)
      }
      const final=student.items.find(i=>i.type==='course')
      assert.equal(final.max,10)
      if(partials.includes(null)){assert.equal(final.score,null);stats.finalesPendientes++}
      else {
        near(final.score,(partials[0]+partials[1])/2)
        near(final.score,before.items.find(i=>i.type==='course').score)
        stats.finalesCompletas++
      }
    }
    evidence.push({...stats,actividades:stats.actividades.size})
  }
  fs.writeFileSync(target,JSON.stringify(evidence,null,2)+'\n')
  console.log(JSON.stringify(evidence))
}
main().catch(error=>{console.error(error);process.exitCode=1})
