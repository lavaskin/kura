export interface View {
	scale: number;
	x: number;
	y: number;
}

export interface Point {
	x: number;
	y: number;
}

export const FIT: View = { scale: 1, x: 0, y: 0 };

const LARGEST = 16;

export function zoomedAt(view: View, factor: number, point: Point): View {
	const scale = Math.min(LARGEST, Math.max(1, view.scale * factor));
	if (scale === 1) return FIT;
	const ratio = scale / view.scale;
	return { scale, x: point.x - (point.x - view.x) * ratio, y: point.y - (point.y - view.y) * ratio };
}

export function panned(view: View, by: Point): View {
	return view.scale === 1 ? view : { ...view, x: view.x + by.x, y: view.y + by.y };
}
