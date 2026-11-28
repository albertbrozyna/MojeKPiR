import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { MatDialog } from '@angular/material/dialog';
import { catchError, from, switchMap, throwError } from 'rxjs';
import { StepUpDialog } from './step-up.dialog';

const KOD_STEP_UP = 'auth.step_up_wymagany';

/** Na 403 `auth.step_up_wymagany` otwiera dialog potwierdzenia i po sukcesie ponawia żądanie. */
export const stepUpInterceptor: HttpInterceptorFn = (req, next) => {
  const dialog = inject(MatDialog);
  return next(req).pipe(
    catchError((err: unknown) => {
      const wymagany =
        err instanceof HttpErrorResponse &&
        err.status === 403 &&
        (err.error as { code?: string } | null)?.code === KOD_STEP_UP &&
        !req.url.startsWith('/bff/step-up');
      if (!wymagany) {
        return throwError(() => err);
      }
      return from(dialog.open<StepUpDialog, void, boolean>(StepUpDialog).afterClosed()).pipe(
        switchMap((ok) => (ok ? next(req) : throwError(() => err))),
      );
    }),
  );
};
