import { useId, useState } from 'react'
import { CheckIcon, TextField } from '@/shared/ui'
import { evaluatePassword } from '../passwordRules'

interface NewPasswordFieldsProps {
  password: string
  onPasswordChange: (value: string) => void
  confirmPassword: string
  onConfirmPasswordChange: (value: string) => void
  label?: string
  confirmLabel?: string
  /** Server-side validation error for the password field (if any). */
  serverError?: string | undefined
  /** True after the user attempts to submit the form, highlighting any remaining unmet rules. */
  submitted: boolean
}

/**
 * Reusable new-password + live requirements checklist + confirm-password fields (ADR-0036).
 * Shared across Sign up, Reset password, and Change password.
 */
export function NewPasswordFields({
  password,
  onPasswordChange,
  confirmPassword,
  onConfirmPasswordChange,
  label = 'Password',
  confirmLabel = 'Confirm password',
  serverError,
  submitted,
}: NewPasswordFieldsProps) {
  const checklistId = useId()
  const [confirmTouched, setConfirmTouched] = useState(false)

  const evaluation = evaluatePassword(password)
  const passwordError =
    serverError ??
    (submitted && !evaluation.isValid
      ? password.length === 0
        ? 'Enter a password.'
        : 'Meet all password requirements below.'
      : undefined)

  const showMismatch =
    confirmPassword.length > 0
      ? password !== confirmPassword
      : submitted || (confirmTouched && password.length > 0)
  const confirmError = showMismatch
    ? confirmPassword.length === 0
      ? 'Confirm your password.'
      : "Passwords don't match."
    : undefined

  return (
    <div className="flex flex-col gap-4">
      <div className="flex flex-col gap-2">
        <TextField
          label={label}
          type="password"
          value={password}
          onChange={(e) => onPasswordChange(e.target.value)}
          autoComplete="new-password"
          describedBy={checklistId}
          error={passwordError}
        />

        <div
          id={checklistId}
          className="rounded-control border-2 border-line bg-beige px-3.5 py-3"
        >
          <p className="mb-2 font-mono text-xs uppercase tracking-[0.12em] text-ink-muted">
            {evaluation.isValid ? 'Password requirements — all met' : 'Password requirements'}
          </p>
          <ul className="flex flex-col gap-1.5 text-sm">
            {evaluation.rules.map((rule) => {
              const highlightMissing = submitted && !rule.met
              return (
                <li
                  key={rule.id}
                  data-met={rule.met ? 'true' : 'false'}
                  className={`flex items-center gap-2 ${
                    rule.met
                      ? 'text-ink'
                      : highlightMissing
                        ? 'font-bold text-pink-text'
                        : 'text-ink-muted'
                  }`}
                >
                  <span
                    aria-hidden="true"
                    className={`inline-flex size-4 shrink-0 items-center justify-center rounded-full border-2 ${
                      rule.met
                        ? 'border-ink bg-yellow text-ink'
                        : highlightMissing
                          ? 'border-pink-text bg-cream'
                          : 'border-ink-muted bg-cream'
                    }`}
                  >
                    {rule.met && <CheckIcon size={12} />}
                  </span>
                  <span className="sr-only">{rule.met ? 'Met: ' : 'Not met: '}</span>
                  <span>{rule.label}</span>
                </li>
              )
            })}
          </ul>
        </div>
      </div>

      <TextField
        label={confirmLabel}
        type="password"
        value={confirmPassword}
        onChange={(e) => onConfirmPasswordChange(e.target.value)}
        onBlur={() => setConfirmTouched(true)}
        autoComplete="new-password"
        error={confirmError}
      />
    </div>
  )
}
