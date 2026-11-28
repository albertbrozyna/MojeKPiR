/** Ręcznie typowane odpowiedzi BFF/kontekstu — snapshot OpenAPI nie opisuje schematów odpowiedzi (BACKLOG O-F1a-1). */
export interface PozycjaMenu {
  kod: string;
  etykieta: string;
  sciezka: string;
  ikona: string | null;
  wymaganeUprawnienie: string | null;
  kolejnosc: number;
  grupa: string;
}

export interface Firma {
  id: string;
  nazwa: string;
}

export interface Kontekst {
  contractVersion: string;
  userId: string;
  email: string;
  emailConfirmed: boolean;
  channel: string;
  authenticationMethods: string[];
  authTime: string | null;
  activeFirm: Firma | null;
  firms: Firma[];
  mfaEnabled: boolean;
  mfaRequired: boolean;
  navigation: PozycjaMenu[];
  features: Record<string, boolean>;
}

export interface CsrfOdpowiedz {
  headerName: string;
  token: string;
}

export type WynikLogowania =
  | { authenticated: true; tenantId: string | null }
  | { authenticated: false; mfaRequired: true; mfaToken: string };

/** Podzbiór RFC 9457 używany przez API (`code` w rozszerzeniach). */
export interface ProblemDetails {
  title?: string;
  detail?: string;
  status?: number;
  code?: string;
  errors?: Record<string, string[]>;
}
