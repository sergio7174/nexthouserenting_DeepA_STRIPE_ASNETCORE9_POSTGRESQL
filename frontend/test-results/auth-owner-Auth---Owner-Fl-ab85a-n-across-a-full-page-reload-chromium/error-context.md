# Instructions

- Following Playwright test failed.
- Explain why, be concise, respect Playwright best practices.
- Provide a snippet of code with the fix, if possible.

# Test info

- Name: auth-owner.spec.ts >> Auth - Owner Flow (E2E) >> persists Owner session across a full page reload
- Location: e2e\auth-owner.spec.ts:16:3

# Error details

```
Error: expect(page).toHaveURL(expected) failed

Expected pattern: /\/owner(\/ownerdashboard|\/dashboard)?/i
Received string:  "http://localhost:3000/login?next=%2Fowner%2Fownerdashboard"
Timeout: 5000ms

Call log:
  - Expect "toHaveURL" with timeout 5000ms
    5 × locator resolved to <html lang="en">…</html>
      - unexpected value "http://localhost:3000/login"
    8 × locator resolved to <html lang="en">…</html>
      - unexpected value "http://localhost:3000/login?next=%2Fowner%2Fownerdashboard"

```

```yaml
- link "Back?":
  - /url: /
- strong: RentControl
- img "Owner-login-image"
- heading "Welcome Back Guest" [level=2]
- heading "Enter your credentials to manage your premium assets." [level=6]
- text: ✉ Email Address
- textbox "alex.sterling@corporate.com"
- text: 🔑 Password
- link "Forgot password?":
  - /url: "#"
- textbox "🔑 Password":
  - /placeholder: ••••••••
- text: Not Account?
- link "Register":
  - /url: /register
- button "Secure Sign In" [disabled]
- paragraph: "\"RentControl has redefined how we monitor our global luxury portfolio. The clarity is unparalleled.\""
- strong: Julian Vane
- text: Director of Operations, Vane Estates
- button "Open AI Rental Assistant"
- region "Notifications Alt+T"
- button "Open Next.js Dev Tools":
  - img
- alert
```

# Test source

```ts
  1  | // ============================================================================
  2  | // FILE: e2e/auth-owner.spec.ts
  3  | // PURPOSE: Focused Playwright E2E spec for Owner authentication & navigation
  4  | // ============================================================================
  5  | import { test, expect } from '@playwright/test';
  6  | import { mockLoginAsRole, ROLE_DASHBOARD_ROUTES } from './helpers/auth';
  7  | 
  8  | test.describe('Auth - Owner Flow (E2E)', () => {
  9  |   test('logs in an Owner via mocked API and redirects to the Owner dashboard', async ({ page }) => {
  10 |     await mockLoginAsRole(page, 'Owner');
  11 | 
  12 |     await expect(page).not.toHaveURL(/\/login$/);
  13 |     await expect(page).toHaveURL(ROLE_DASHBOARD_ROUTES.Owner);
  14 |   });
  15 | 
  16 |   test('persists Owner session across a full page reload', async ({ page }) => {
  17 |     await mockLoginAsRole(page, 'Owner');
  18 | 
> 19 |     await expect(page).toHaveURL(ROLE_DASHBOARD_ROUTES.Owner);
     |                        ^ Error: expect(page).toHaveURL(expected) failed
  20 |     const currentUrl = page.url();
  21 | 
  22 |     await page.reload();
  23 |     await expect(page).toHaveURL(currentUrl);
  24 |   });
  25 | });
```