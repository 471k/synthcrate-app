/** True when a refused request carries this machine-readable `code` (the API's ExceptionMiddleware). */
export function hasErrorCode(err: unknown, code: string): boolean {
  return typeof err === "object" && err !== null && "data" in err &&
    typeof err.data === "object" && err.data !== null && "code" in err.data && err.data.code === code;
}
