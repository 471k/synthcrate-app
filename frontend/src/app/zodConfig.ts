import { z } from "zod";

// CE1 (D21): Zod 4 probes whether `eval` is allowed (`Function("")`) and, if so, compiles faster parsers with it. Under
// the enforced CSP (`script-src` without 'unsafe-eval') that probe is a violation on every page. Jitless mode skips the
// probe and the compiled parsers. Imported first in main.tsx, so it runs before any schema parses.
z.config({ jitless: true });
