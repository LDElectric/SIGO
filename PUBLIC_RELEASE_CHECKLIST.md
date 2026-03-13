# Public Release Checklist

This checklist is intended for the first public publication of this repository.

## 1. Repository naming

GitHub repository names cannot contain spaces. Use a valid slug such as:

- SIGO-Sistema-Interligado-de-Gestao-de-dados-Operacionais

Current published repository:

- https://github.com/LDElectric/SIGO

## 2. Source and security hardening

- [x] Default hardcoded admin credential removed
- [x] Bootstrap admin requires environment variable `SIGO_BOOTSTRAP_ADMIN_PASSWORD`
- [x] Password hashing migrated to PBKDF2 with legacy compatibility
- [x] Temporary password generation uses cryptographic RNG
- [x] Public docs updated with bootstrap security instructions

## 3. Repository hygiene

- [x] `.gitignore` excludes build artifacts and local database files
- [x] Backup suffixes are ignored
- [x] Build validated in `Release` configuration

## 4. Licensing and publication terms

- [x] MIT replaced by non-commercial source-available terms
- [x] README updated to reflect commercial restrictions

## 5. Manual final steps (GitHub account required)

- [x] Create the GitHub repository (empty, no auto-generated files)
- [x] Configure git identity if not set:
  - `git config --global user.name "YOUR_NAME"`
  - `git config --global user.email "YOUR_EMAIL"`
- [x] Commit local repository:
  - `git commit -m "chore: first public release"`
- [x] Set main branch and remote:
  - `git branch -M main`
  - `git remote add origin https://github.com/<YOUR_USER>/SIGO-Sistema-Interligado-de-Gestao-de-dados-Operacionais.git`
- [x] Push:
  - `git push -u origin main`

## 6. Recommended post-publish actions

- [ ] Enable branch protection for `main`
- [ ] Add repository topics and description
- [x] Create first release tag
  - `v1.0.0`
