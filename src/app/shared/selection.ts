import { signal } from '@angular/core';

export type SelectionItem = number | readonly number[];

function idsOf(item: SelectionItem): readonly number[] {
	return typeof item === 'number' ? [item] : item;
}

function contains(item: SelectionItem, id: number): boolean {
	return typeof item === 'number' ? item === id : item.includes(id);
}

export class Selection {
	private readonly chosen = signal<ReadonlySet<number>>(new Set());
	private anchor: number | null = null;

	readonly ids = this.chosen.asReadonly();

	constructor(private readonly order: () => readonly SelectionItem[]) {}

	toggle(id: number): void {
		this.anchor = id;
		const group = this.groupOf(id);
		this.chosen.update((chosen) => {
			const next = new Set(chosen);
			if (chosen.has(id)) {
				for (const item of group) next.delete(item);
			} else {
				for (const item of group) next.add(item);
			}
			return next;
		});
	}

	extendTo(id: number): void {
		const order = this.order();
		const from = this.anchor === null ? -1 : order.findIndex((item) => contains(item, this.anchor!));
		const to = order.findIndex((item) => contains(item, id));
		if (from < 0 || to < 0) {
			this.anchor = id;
			const group = this.groupOf(id);
			this.chosen.update((chosen) => new Set([...chosen, ...group]));
			return;
		}
		const range = order.slice(Math.min(from, to), Math.max(from, to) + 1).flatMap(idsOf);
		this.chosen.update((chosen) => new Set([...chosen, ...range]));
	}

	selectAll(): void {
		this.chosen.set(new Set(this.order().flatMap(idsOf)));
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

	private groupOf(id: number): readonly number[] {
		const found = this.order().find((item) => contains(item, id));
		return found === undefined ? [id] : idsOf(found);
	}
}
