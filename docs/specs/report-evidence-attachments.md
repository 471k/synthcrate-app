# Evidence attachments on reports and appeals (F16)

**Owner:** Phi / Legal · **Status:** text and URLs only (risk-areas P5, 2026-11-28)

## Question
Should reporters (rights claims, impersonation) and creators (appeals) be able to attach files as evidence: audio
stems, project files, screenshots, contracts?

## Today
- Reports carry an explanation (up to 2,000 characters), an optional claimed-work URL and an impersonated-party name.
- Appeals carry text (up to 2,000 characters), which can include links.
- URLs are stored and never fetched by the server.
- The template's conduct-report attachments were dropped when it became `ContentReport` (P5), so the orphan sweep no
  longer reads them.

## Why it is not built yet
- **Upload-abuse surface:** anonymous reporters would get an upload path (malware, illegal content, storage abuse).
  Every P3 control (server-built keys, sniffing, quotas) would need an anonymous variant.
- **Storage and retention:** evidence holds personal data and possibly third-party copyrighted audio. A retention
  period (F1) and access rules (admins only, audit-logged reads) are needed.
- **Privacy:** contracts and IDs are sensitive; scanning and encryption at rest to decide.

## Options
1. **Keep text and URLs** (today). Reporters host evidence elsewhere; admins open links themselves.
2. **Signed-in uploads only**, for appeals and for reports from signed-in accounts: reuse the P3 staging, sniff and copy
   flow with an evidence-specific allow-list (PDF, PNG, JPEG, audio) and small caps; private bucket prefix; no public
   URL.
3. **Email intake** for rights holders (a monitored address), outside the product.

## Recommendation
Option 2 for **appeals first**: creators often need to show project or session files, as Traxsource's review process
allows. Use a private prefix, a 50 MB cap per appeal, admins-only presigned reads, and a retention aligned with F1.
Keep anonymous reports text-only. Decide with Legal before building.
