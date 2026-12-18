import { afterNextRender, DestroyRef, Directive, ElementRef, inject, signal } from '@angular/core';

@Directive({
	selector: '[kuraInView]',
	exportAs: 'kuraInView',
})
export class InView {
	readonly visible = signal(false);

	constructor() {
		const element = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;
		const destroyRef = inject(DestroyRef);
		afterNextRender(() => {
			const observer = new IntersectionObserver(([entry]) => this.visible.set(entry.isIntersecting), { rootMargin: '800px' });
			observer.observe(element);
			destroyRef.onDestroy(() => observer.disconnect());
		});
	}
}
