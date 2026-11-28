import { HttpErrorResponse } from '@angular/common/http';
import { ProblemDetails } from './models';

export function problemZBledu(err: unknown): ProblemDetails {
  if (err instanceof HttpErrorResponse && err.error && typeof err.error === 'object') {
    return { status: err.status, ...(err.error as ProblemDetails) };
  }
  return { status: err instanceof HttpErrorResponse ? err.status : 0 };
}
