/**
 * Password complexity rules for new passwords (ADR-0036). Mirrors `PasswordPolicy.cs` and ASP.NET Core Identity's
 * ASCII character checks so live UI feedback and server-side validation always agree.
 */
export const PASSWORD_MIN_LENGTH = 8
export const PASSWORD_MAX_LENGTH = 128

export type PasswordRuleId = 'length' | 'uppercase' | 'lowercase' | 'digit' | 'special'

export interface PasswordRuleResult {
  id: PasswordRuleId
  label: string
  message: string
  met: boolean
}

export interface PasswordEvaluation {
  rules: PasswordRuleResult[]
  unmetRules: PasswordRuleResult[]
  isValid: boolean
}

interface PasswordRuleDefinition {
  id: PasswordRuleId
  label: string
  message: string
  test: (password: string) => boolean
}

const RULES: readonly PasswordRuleDefinition[] = [
  {
    id: 'length',
    label: '8 to 128 characters',
    message: 'Use 8 to 128 characters.',
    test: (p) => p.length >= PASSWORD_MIN_LENGTH && p.length <= PASSWORD_MAX_LENGTH,
  },
  {
    id: 'uppercase',
    label: 'An uppercase letter (A–Z)',
    message: 'Include at least one uppercase letter.',
    test: (p) => /[A-Z]/.test(p),
  },
  {
    id: 'lowercase',
    label: 'A lowercase letter (a–z)',
    message: 'Include at least one lowercase letter.',
    test: (p) => /[a-z]/.test(p),
  },
  {
    id: 'digit',
    label: 'A number (0–9)',
    message: 'Include at least one number.',
    test: (p) => /[0-9]/.test(p),
  },
  {
    id: 'special',
    label: 'A special character (e.g. !@#$)',
    message: 'Include at least one special character.',
    test: (p) => /[^a-zA-Z0-9]/.test(p),
  },
]

export function evaluatePassword(password: string): PasswordEvaluation {
  const rules = RULES.map((rule) => ({
    id: rule.id,
    label: rule.label,
    message: rule.message,
    met: rule.test(password),
  }))
  const unmetRules = rules.filter((r) => !r.met)
  return { rules, unmetRules, isValid: unmetRules.length === 0 }
}

export function getPasswordViolations(password: string): string[] {
  return evaluatePassword(password).unmetRules.map((r) => r.message)
}

export function passwordsMatch(password: string, confirmPassword: string): boolean {
  return confirmPassword.length > 0 && password === confirmPassword
}
