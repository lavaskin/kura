import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { ApplicationConfig, inject, provideAppInitializer, provideBrowserGlobalErrorListeners } from '@angular/core';
import { provideRouter, TitleStrategy, withComponentInputBinding } from '@angular/router';
import { provideSpartanHlm } from '@spartan-ng/helm/utils';
import { routes } from './app.routes';
import { SessionService } from './services/session.service';
import { signInInterceptor } from './shared/sign-in';
import { KuraTitleStrategy } from './shared/title-strategy';

export const appConfig: ApplicationConfig = {
	providers: [
		provideBrowserGlobalErrorListeners(),
		provideAppInitializer(() => inject(SessionService).load()),
		provideRouter(routes, withComponentInputBinding()),
		provideHttpClient(withInterceptors([signInInterceptor])),
		provideSpartanHlm(),
		{ provide: TitleStrategy, useClass: KuraTitleStrategy },
	],
};
