import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { Firma } from './models';

export interface MfaSetup {
  otpAuthUri: string;
  secret: string;
}

export interface Sesja {
  id: string;
  name: string | null;
  device: string;
  createdAt: string;
  lastUsedAt: string;
  expiresAt: string;
  isCurrent: boolean;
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

  zmienHaslo(currentPassword: string, newPassword: string): Promise<unknown> {
    return firstValueFrom(
      this.http.post('/api/v1/account/change-password', { currentPassword, newPassword }),
    );
  }

  zmienEmail(newEmail: string, currentPassword: string): Promise<unknown> {
    return firstValueFrom(
      this.http.post('/api/v1/account/change-email', { newEmail, currentPassword }),
    );
  }

  potwierdzZmianeEmaila(newEmail: string, token: string): Promise<unknown> {
    return firstValueFrom(
      this.http.post('/api/v1/account/confirm-email-change', { newEmail, token }),
    );
  }

  sesje(): Promise<Sesja[]> {
    return firstValueFrom(this.http.get<Sesja[]>('/api/v1/account/sessions'));
  }

  odwolajSesje(id: string): Promise<unknown> {
    return firstValueFrom(this.http.delete(`/api/v1/account/sessions/${id}`));
  }

  odwolajWszystkie(): Promise<unknown> {
    return firstValueFrom(this.http.post('/api/v1/account/sessions/revoke-all', {}));
  }
}
