# Legal documents (internal)

These notes are for the operator and for people maintaining NeedleBase. They are **not** shown on the website or in the app.

## What is published

- Privacy Policy: `privacy-policy.md`, web `/Privacy`, MAUI `PrivacyPage`. Keep all three in sync.
- Terms and Conditions: `terms-and-conditions.md`, web `/Terms`, MAUI `TermsPage`. Keep all three in sync.

User-facing copies should not contain `[TO CONFIRM]` markers or a "Draft for review / not legal advice" banner.

## Account deletion (built, 13 November 2026)

- In the app: **More → Your account → Delete account** (password and a typed confirmation).
- On the web: `/account/delete` (linked from the landing footer, the signed-in footer, the auth layout, the Privacy Policy, and the Change password page).
- A staff delete removes only that sign-in.
- An Owner delete closes the shop, signs everyone out, and purges hosted shop records immediately (the activity log is kept for up to 730 days).
- People who cannot sign in can still request deletion by email or WhatsApp, normally actioned within 30 days.
- The published Privacy Policy and Terms describe this. Keep those copies in sync if the behaviour changes.

## Still outstanding (cannot be fixed by the documents alone)

1. **Lawyer review.** A qualified Ghanaian lawyer should still review both documents before they are treated as final legal advice. The published pages no longer carry that banner.
2. **Data Protection Commission registration.** HelmutCode Solutions is not registered. Act 843 requires a data controller who intends to process personal data to register (sections 27, 46 and 53). The published documents state the fact honestly and do not promise registration. Register at https://app.dpc.gov.gh/ before relying on production processing; then update the factual status line in both documents.
3. **One-year purge is not automatic.** Shop data is kept for one year after a shop simply stops using NeedleBase (if no deletion request). Nothing in the product deletes those shops when the year is up, so that promise still depends on doing it by hand until a purge worker is built.
4. **Company registration number** is omitted because it has not been provided. Add it to the Terms if one is confirmed.

## Terms and landing prices (plan prices 18 November 2026; customer email 26 November 2026)

The published Terms (`terms-and-conditions.md`, web `/Terms`, and MAUI `TermsPage`) and the public landing-page prices were updated on 18 November 2026 to match the decided plans. Keep the three Terms copies in sync. Do not change those public prices or the published Terms again unless asked.

The Terms include the published plan prices (excluding VAT), a 30-day notice before a price change, Free-plan rules (one phone, 10 customers and 20 orders ever created, no NeedleBase sync or backup, "Save a copy"), export for paid and lapsed read-only shops, and one-year hosted retention after a paid shop lapses. Complimentary or specially agreed keys can still be agreed in writing.

**Customer email (26 November 2026):** Privacy Policy and Terms (all three copies each) describe optional customer email, a separate email opt-in, transactional order-status and payment-receipt emails (receipt may include a PDF attachment generated on send, not stored in blob), and that this is not marketing. Keep `docs/legal/`, web `/Privacy` `/Terms`, and MAUI Privacy/Terms pages in sync.

**Expenses (1 December 2026, applied after the user's sign-off):** Terms "Business Data" definition now includes expense records (all three copies). Privacy Policy section 2 (all three copies) has an "Expense records" item: money paid out, type of cost, date, optional note and order link, who recorded or voided it, Owner and Managers only, and that a note may name a member of staff (e.g. "Kofi's pay") so notes should stay to what the shop needs. The landing Workshop highlight now reads "Monthly reports with profit after costs" (Production says "Everything in Workshop"). Prices unchanged. The final legal text should still be reviewed by the user or their lawyer.

**Correction email (1 December 2026, applied after the user's sign-off):** Privacy (all three copies) now names "a correction email if the workshop voids a payment the customer already had a receipt for" in the email opt-in item, "(or a correction email when a payment that had a receipt email is voided)" in the uses, and "order-status, payment-receipt and payment-correction messages" in the sharing list; Terms (all three copies) third-party list says "order-status, payment-receipt and payment-correction emails". The final legal text should still be reviewed by the user or their lawyer.

**Customer spreadsheet import (8 December 2026, PROPOSED — not applied):** C6 flagged the Privacy/Terms lines for import. They stay **PROPOSED only** until the user signs off. Proposed Privacy: "A workshop can also add customers by uploading a spreadsheet. The workshop must have collected those details fairly and may only upload customers it serves. Uploaded files are deleted from NeedleBase within 7 days." Proposed Terms: "You are responsible for having the right to upload customer details you import." Do not edit the published three copies until sign-off. See [web-customers-plan.md §9](../../.cursor/skills/needlebase-plans/web-customers-plan.md).

**Still pending:** the Play Store privacy form; lawyer review of the import PROPOSED wording (and earlier PROPOSED web-extras lines in web-plan §9). Free phone-only mode, "Save a copy", paid export, usage meters, upgrading from Free, paid-plan emails, PDF receipts (phone share), customer email channel, profit/monthly reports, expenses and web customer import (C1–C6) are built. Workshop step 7: photos (Cloudflare R2) **not built**.

## Contacts and facts already confirmed

- Legal operator: HelmutCode Solutions (brand: HelmutCode). Address: YN13 Flask Street, Ghana.
- Email: helmutessien@gmail.com. WhatsApp: +233 50 078 5153 (also the data-protection contact; no named Data Protection Supervisor is claimed).
- Hosting: MonsterASP.NET in Europe (needlebase.runasp.net). Email: Gmail SMTP or Resend. WhatsApp notices: Meta.
- Licence keys are issued off the app after WhatsApp or email contact. The public landing page and the Terms show the published plan prices (excluding VAT). No in-app billing. Effective date of the published documents: 1 January 2027; do not present them as already in force before that date. Terms last updated: 1 December 2026. Privacy Policy last updated: 1 December 2026.
- Shop data on the hosted service is kept one year after a shop stops using NeedleBase (if no deletion request), then deleted. Audit log default: 730 days. Verified deletion or copy requests: normally within 30 days.
- Minimum age for shop accounts: 18.
