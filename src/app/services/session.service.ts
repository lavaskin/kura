import { HttpClient } from '@angular/common/http';
import { computed, inject, Injectable, signal } from '@angular/core';
import { Session } from '@app/models/session';
import { API } from '@app/shared/api';
import { firstValueFrom } from 'rxjs';

const SESSION = `${API}/session`;

@Injectable({ providedIn: 'root' })
export class SessionService {
	private readonly http = inject(HttpClient);

	readonly session = signal<Session | null>(null);
	private readonly failed = signal<unknown>(null);
	readonly loadError = computed(() => (this.session() === null ? this.failed() : null));
	readonly thisPc = computed(() => this.session()?.device === 'this');
	readonly signedIn = computed(() => this.session()?.signedIn === true);

	async load(): Promise<void> {
		try {
			this.session.set(await firstValueFrom(this.http.get<Session>(SESSION)));
			this.failed.set(null);
		} catch (error) {
			this.failed.set(error);
		}
	}

	async signIn(password: string): Promise<void> {
		await firstValueFrom(this.http.post(SESSION, { password }));
	}

	async signOut(): Promise<void> {
		await firstValueFrom(this.http.delete(SESSION));
	}

	async setPassword(password: string): Promise<void> {
		await firstValueFrom(this.http.put(`${SESSION}/password`, { password }));
		await this.load();
	}

	async removePassword(): Promise<void> {
		await firstValueFrom(this.http.delete(`${SESSION}/password`));
		await this.load();
	}

	async signOutEverywhere(): Promise<void> {
		await firstValueFrom(this.http.post(`${SESSION}/sign-out-everywhere`, null));
	}
}
