import { ApplicationInitStatus } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { appConfig } from './app.config';

describe('appConfig', () => {
  it('uruchamia aplikację także bez sesji', async () => {
    TestBed.configureTestingModule({
      providers: [...appConfig.providers, provideHttpClientTesting()],
    });
    const start = TestBed.inject(ApplicationInitStatus);
    const http = TestBed.inject(HttpTestingController);
    const odpowiadaj = setInterval(() => {
      http.match(() => true).forEach((r) => r.flush({}, { status: 401, statusText: 'x' }));
    });
    try {
      await start.donePromise;
    } finally {
      clearInterval(odpowiadaj);
    }
    expect(start.done).toBe(true);
  });
});
