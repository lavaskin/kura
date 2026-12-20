import { signal } from '@angular/core';

export class Selection {
	private readonly chosen = signal<ReadonlySet<number>>(new Set());
	private anchor: number | null = null;

	readonly ids = this.chosen.asReadonly();

	constructor(private readonly order: () => readonly number[]) {}

	toggle(id: number): void {
		this.anchor = id;
		this.chosen.update((chosen) => {
			const next = new Set(chosen);
			if (!next.delete(id)) next.add(id);
			return next;
		});
	}

	extendTo(id: number): void {
		const order = this.order();
		const from = this.anchor === null ? -1 : order.indexOf(this.anchor);
		const to = order.indexOf(id);
		if (from < 0 || to < 0) {
			this.anchor = id;
			this.chosen.update((chosen) => new Set([...chosen, id]));
			return;
		}
		const range = order.slice(Math.min(from, to), Math.max(from, to) + 1);
		this.chosen.update((chosen) => new Set([...chosen, ...range]));
	}

	selectAll(): void {
		this.chosen.set(new Set(this.order()));
	}

	set(ids: Iterable<number>): void {
		this.chosen.set(new Set(ids));
	}

	clear(): void {
		this.chosen.set(new Set());
		this.anchor = null;
	}

	remove(ids: readonly number[]): void {
		const gone = new Set(ids);
		if (this.anchor !== null && gone.has(this.anchor)) this.anchor = null;
		this.chosen.update((chosen) => new Set([...chosen].filter((id) => !gone.has(id))));
	}
}
