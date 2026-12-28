import { describe, expect, it } from 'vitest'
import { AMOUNT_COMMA_ERROR, AMOUNT_DECIMALS_ERROR, AMOUNT_FORMAT_ERROR, parseAmount } from '../../src/accounting/utils/parse-amount'

describe('parseAmount', () => {
  it.each([
    ['', 0],
    ['100', 10000],
    ['100.50', 10050],
    [' 12 ', 1200],
    ['.5', 50],
    ['0.29', 29],
    ['1,500', 150000],
    ['1,500.50', 150050],
    ['1,000,000.01', 100000001],
  ])('"%s" son %i centavos', (text, cents) => {
    expect(parseAmount(text)).toEqual({ cents, error: null })
  })

  it.each(['100,50', '1,5', '1,5000', '1500,50', '1.500,50', '12,34,567'])('"%s" se rechaza explicando la coma: nunca se reinterpreta', (text) => {
    expect(parseAmount(text)).toEqual({ cents: 0, error: AMOUNT_COMMA_ERROR })
  })

  it('más de dos decimales se rechaza en vez de redondear', () => {
    expect(parseAmount('100.505')).toEqual({ cents: 0, error: AMOUNT_DECIMALS_ERROR })
  })

  it.each(['abc', '-5', '$100', '1e3', '10 000'])('"%s" no es un importe', (text) => {
    expect(parseAmount(text)).toEqual({ cents: 0, error: AMOUNT_FORMAT_ERROR })
  })
})

describe('parseAmount Colombia', () => {
  it.each([['1.500',150000],['100,50',10050],['1.500,50',150050],['1500',150000],['0,29',29]])('"%s" CO son %i centavos',(text,cents)=>{
    expect(parseAmount(text,'CO')).toEqual({cents,error:null})
  })
  it('100.50 en CO se rechaza, no se lee como 100.50 ni 10050',()=>{
    expect(parseAmount('100.50','CO').error).not.toBeNull()
  })
})
