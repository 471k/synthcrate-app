// Tests run in Node, but src is type-checked as browser code (tsconfig.app.json has no Node types). This declares
// the few Node APIs tests use (ActionReceipt.test.tsx reads AuditActions.cs; swRouting.test.ts reads public/sw.js and
// runs it in a sandbox) instead of adding Node types to the whole app. App code must not import them: there is no
// node:fs or node:vm in a browser.
declare module "node:fs" {
  export function readFileSync(path: string, encoding: "utf8"): string;
}

declare module "node:vm" {
  export function runInNewContext(code: string, contextObject: object): unknown;
}
