import { execFileSync } from "node:child_process";

// CE5 (D21): Playwright stops the server process, but a killed `docker run` client leaves its container running.
export default function teardown(): void {
  try {
    execFileSync("docker", ["rm", "-f", "synthcrate-csp-e2e"], { stdio: "ignore" });
  } catch {
    // Already gone.
  }
}
