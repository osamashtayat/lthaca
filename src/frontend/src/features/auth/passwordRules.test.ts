import { describe, expect, it } from 'vitest'
import { evaluatePassword, getPasswordViolations, passwordsMatch } from './passwordRules'

describe('passwordRules', () => {
  it('accepts a password meeting all 5 requirements', () => {
    const result = evaluatePassword('CorrectHorse1!')
    expect(result.isValid).toBe(true)
    expect(result.unmetRules).toEqual([])
    expect(result.rules.every((r) => r.met)).toBe(true)
  })

  it('lists every unmet requirement for a short lowercase password', () => {
    const result = evaluatePassword('short')
    expect(result.isValid).toBe(false)
    expect(result.unmetRules.map((r) => r.id)).toEqual(['length', 'uppercase', 'digit', 'special'])
  })

  it('reports each individual missing rule', () => {
    expect(getPasswordViolations('lowercase1!')).toEqual(['Include at least one uppercase letter.'])
    expect(getPasswordViolations('UPPERCASE1!')).toEqual(['Include at least one lowercase letter.'])
    expect(getPasswordViolations('NoDigitsHere!')).toEqual(['Include at least one number.'])
    expect(getPasswordViolations('NoSpecialChar1')).toEqual(['Include at least one special character.'])
    expect(getPasswordViolations('Aa1!567')).toEqual(['Use 8 to 128 characters.'])
  })

  it('rejects passwords longer than 128 characters', () => {
    expect(getPasswordViolations(`Aa1!${'x'.repeat(125)}`)).toEqual(['Use 8 to 128 characters.'])
  })

  it('checks password confirmation matching', () => {
    expect(passwordsMatch('Password1!', 'Password1!')).toBe(true)
    expect(passwordsMatch('Password1!', 'Password2!')).toBe(false)
    expect(passwordsMatch('', '')).toBe(false)
  })
})
