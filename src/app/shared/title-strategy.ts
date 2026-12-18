import { inject, Injectable } from '@angular/core';
import { Title } from '@angular/platform-browser';
import { RouterStateSnapshot, TitleStrategy } from '@angular/router';

export const APP_NAME = 'kura';

export function pageTitle(title: string | undefined): string {
	return title ? `${title} | ${APP_NAME}` : APP_NAME;
}

@Injectable()
export class KuraTitleStrategy extends TitleStrategy {
	private readonly title = inject(Title);

	override updateTitle(snapshot: RouterStateSnapshot): void {
		this.title.setTitle(pageTitle(this.buildTitle(snapshot)));
	}
}
