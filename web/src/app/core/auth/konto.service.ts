import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { Firma } from './models';

export interface MfaSetup {
  otpAuthUri: string;
  secret: string;
}

/** Wywołania publicznych endpointów tożsamości i konta (cookie + CSRF dokłada interceptor). */
@Injectable({ providedIn: 'root' })
export class KontoService {
  private readonly http = inject(HttpClient);

  zarejestruj(email: string, password: string): Promise<unknown> {
    return firstValueFrom(this.http.post('/api/v1/auth/register', { email, password }));
  }

  potwierdzEmail(email: string, token: string): Promise<unknown> {
    return firstValueFrom(this.http.post('/api/v1/auth/confirm-email', { email, token }));
  }

  ponowPotwierdzenie(email: string): Promise<unknown> {
    return firstValueFrom(this.http.post('/api/v1/auth/resend-confirmation', { email }));
  }

  zapomnialemHasla(email: string): Promise<unknown> {
    return firstValueFrom(this.http.post('/api/v1/auth/forgot-password', { email }));
  }

  resetujHaslo(email: string, token: string, newPassword: string): Promise<unknown> {
    return firstValueFrom(
      this.http.post('/api/v1/auth/reset-password', { email, token, newPassword }),
    );
  }

  rozpocznijMfa(): Promise<MfaSetup> {
    return firstValueFrom(this.http.post<MfaSetup>('/api/v1/account/mfa/setup', {}));
  }

  potwierdzMfa(code: string): Promise<{ recoveryCodes: string[] }> {
    return firstValueFrom(
      this.http.post<{ recoveryCodes: string[] }>('/api/v1/account/mfa/confirm', { code }),
    );
  }

  utworzFirme(nazwa: string): Promise<Firma> {
    return firstValueFrom(this.http.post<Firma>('/api/v1/firmy', { nazwa }));
  }
}
