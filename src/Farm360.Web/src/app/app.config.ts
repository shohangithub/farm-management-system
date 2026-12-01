import { ApplicationConfig, provideZoneChangeDetection, provideAppInitializer, inject, LOCALE_ID } from '@angular/core';
import { registerLocaleData } from '@angular/common';
import localeBn from '@angular/common/locales/bn';
import { MatPaginatorIntl } from '@angular/material/paginator';
import { loadTranslations, readStoredLanguage } from './core/i18n/i18n.service';
import { TranslatedPaginatorIntl } from './core/i18n/paginator-intl';
import { NavigationError, provideRouter, withNavigationErrorHandler, withRouterConfig } from '@angular/router';
import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { provideAnimations } from '@angular/platform-browser/animations';
import { routes } from './app.routes';
import { authInterceptor } from './core/interceptors/auth.interceptor';
import { languageInterceptor } from './core/interceptors/language.interceptor';
import { warningsInterceptor } from './core/interceptors/warnings.interceptor';
import { AuthService } from './core/services/auth.service';
import { provideEchartsCore } from 'ngx-echarts';
import { provideCharts, withDefaultRegisterables } from 'ng2-charts';

// Bangla month and day names for DatePipe when the interface is in Bangla. Digits stay Latin.
registerLocaleData(localeBn, 'bn');

export const appConfig: ApplicationConfig = {
  providers: [
    provideZoneChangeDetection({ eventCoalescing: true }),
    provideAppInitializer(() => loadTranslations(readStoredLanguage())),
    provideAppInitializer(() => inject(AuthService).initializeSession()),
    { provide: LOCALE_ID, useFactory: () => (readStoredLanguage() === 'bn' ? 'bn' : 'en-US') },
    { provide: MatPaginatorIntl, useClass: TranslatedPaginatorIntl },
    provideRouter(routes, withRouterConfig({ onSameUrlNavigation: 'reload' }), withNavigationErrorHandler(reloadOnStaleChunk)),
    provideHttpClient(withInterceptors([languageInterceptor, authInterceptor, warningsInterceptor])),
    provideAnimations(),
    provideEchartsCore({ echarts: () => import('echarts') }),
    provideCharts(withDefaultRegisterables())
  ],
};

/**
 * After a new version is deployed, a tab that is still open asks for page code (chunk-XXXX.js) that the
 * server no longer has. Instead of failing silently, load the address fresh once — that pulls the new
 * version. The session flag stops a reload loop if the file is really missing.
 */
function reloadOnStaleChunk(error: NavigationError): void {
  const message = String((error.error as Error | undefined)?.message ?? error.error ?? '');
  const staleChunk = /Failed to fetch dynamically imported module|Importing a module script failed|error loading dynamically imported module|ChunkLoadError/i.test(message);
  if (!staleChunk) return;
  const key = 'farm360-chunk-reload';
  try {
    if (sessionStorage.getItem(key) === error.url) return;
    sessionStorage.setItem(key, error.url);
  } catch {
    // Storage blocked: still try one reload.
  }
  window.location.assign(error.url);
}
