import { expect,test } from 'vitest'
import { params,num,date,labelType } from './api'
test('los filtros conservan 0 y false y codifican Unicode',()=>{
  expect(params({state:'',zero:0,q:'Lucía',active:false})).toBe('?zero=0&q=Luc%C3%ADa&active=false')
})
test('cero, datos ausentes y tipos de actividades son distintos',()=>{
  expect(num(0,0)).toBe('0')
  expect(num(null,0)).toBe('—')
  expect(date(null)).toBe('Sin fecha')
  expect(labelType('assign')).toBe('Tarea')
})
