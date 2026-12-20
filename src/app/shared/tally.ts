export class Tally {
	static readonly empty = new Tally(new Map());

	private constructor(private readonly times: ReadonlyMap<number, number>) {}

	get size(): number {
		return this.times.size;
	}

	with(id: number, by: 1 | -1): Tally {
		const times = (this.times.get(id) ?? 0) + by;
		const next = new Map(this.times);
		if (times > 0) {
			next.set(id, times);
		} else {
			next.delete(id);
		}
		return new Tally(next);
	}
}
