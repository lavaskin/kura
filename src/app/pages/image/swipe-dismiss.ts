import { Directive, ElementRef, inject, output, signal } from '@angular/core';
import { Point } from '@app/components/image-stage/zoom';
import { SheetSwipe, SheetSwipeAction } from './sheet-swipe';

function pointOf({ clientX, clientY }: Touch): Point {
	return { x: clientX, y: clientY };
}

@Directive({
	selector: '[kuraSwipeDismiss]',
	host: {
		'[style.translate]': 'offset() === 0 ? null : "0 " + offset() + "px"',
		'[class.transition-none]': 'dragging()',
		'(touchstart)': 'started($event)',
		'(touchmove)': 'moved($event)',
		'(touchend)': 'ended($event)',
		'(touchcancel)': 'apply(swipe.cancel())',
	},
})
export class SwipeDismiss {
	readonly dismissed = output({ alias: 'kuraSwipeDismiss' });

	protected readonly offset = signal(0);
	protected readonly dragging = signal(false);
	protected readonly swipe = new SheetSwipe();
	private readonly host = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;

	protected started(event: TouchEvent): void {
		if (event.touches.length !== 1) {
			this.apply(this.swipe.cancel());
			return;
		}
		if (event.target instanceof Element && event.target.closest('input, textarea')) return;
		this.swipe.start(pointOf(event.touches[0]), event.timeStamp);
	}

	protected moved(event: TouchEvent): void {
		const action = this.swipe.move(pointOf(event.touches[0]), event.timeStamp, this.atScrollTop(event.target));
		if (action.kind === 'offset') event.preventDefault();
		this.apply(action);
	}

	protected ended(event: TouchEvent): void {
		this.apply(this.swipe.end(this.host.clientHeight, event.timeStamp));
	}

	protected apply(action: SheetSwipeAction): void {
		if (action.kind === 'none') return;
		this.dragging.set(action.kind === 'offset');
		switch (action.kind) {
			case 'offset':
				this.offset.set(action.offset);
				return;
			case 'springBack':
				this.offset.set(0);
				return;
			case 'dismiss':
				this.dismissed.emit();
				return;
		}
	}

	private atScrollTop(target: EventTarget | null): boolean {
		for (let element = target instanceof Element ? target : null; element && element !== this.host; element = element.parentElement) {
			if (element.scrollTop > 0) return false;
		}
		return true;
	}
}
