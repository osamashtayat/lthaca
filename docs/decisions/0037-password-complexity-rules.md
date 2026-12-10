# ADR-0037: Password complexity rules and confirmation

- **Status:** Accepted (amends ADR-0023's password rule)
- **Date:** 2026-12-09

## Context
ADR-0023 configured passwords as length-only (8–128 characters) with a single password input on sign-up, reset and
password change. The product owner requested explicit composition rules (uppercase, lowercase, number and special
character), live UI feedback showing which requirements remain unmet, and a confirm-password field across password
forms.

## Decision
- **Composition rules for new passwords:** every new password (`POST /api/auth/register`, `POST /api/auth/reset-password`,
  `PUT /api/profile/password`) must be 8–128 characters and include at least one ASCII uppercase letter (`A–Z`), one ASCII
  lowercase letter (`a–z`), one ASCII digit (`0–9`), and one non-alphanumeric special character.
- **Enforced in both model validation and Identity:** `PasswordPolicy` (`Ithaca.Application/Auth`) validates request DTOs
  via `IValidatableObject` so every unmet rule is returned together in `400 validation` before token or current-password
  checks run, and `IdentitySetup` mirrors the same `PasswordOptions` flags as defense in depth.
- **Existing passwords are not restricted:** `POST /api/auth/sign-in` and `DELETE /api/profile` do not enforce the new
  composition rules so existing accounts with older passwords can still sign in and delete their accounts.
- **Confirm password is a frontend check:** sign-up, reset password, change password and delete account require typing
  the password twice in the UI; the HTTP JSON request contracts stay unchanged and backward-compatible.

## Consequences
+ Users get immediate, per-requirement guidance as they choose a password, and server-side validation returns every unmet
  rule at once.
+ Existing accounts are never locked out of signing in or deleting their account.
- Slightly more friction when creating or changing a password compared to length-only rules.

## Alternatives rejected
Checking complexity only in Identity (would run after token/current-password checks, breaking check order and burning
lockout attempts on weak new passwords); adding `confirmPassword` to the backend JSON DTOs (unnecessary breaking contract
change for a UI typo guard).
