import {
	afterNextRender,
	ChangeDetectionStrategy,
	Component,
	computed,
	ElementRef,
	inject,
	Injector,
	input,
	linkedSignal,
	Signal,
	viewChild,
} from '@angular/core';
import { SessionService } from '@app/services/session.service';
import { ImageEdits } from '@app/shared/image-edits';
import { sourceLink } from '@app/shared/image-source';
import { PhoneWidth } from '@app/shared/phone-width';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucidePencil } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmTooltipImports } from '@spartan-ng/helm/tooltip';

@Component({
	selector: 'div[kura-image-source]',
	imports: [NgIcon, HlmButtonImports, HlmInputImports, HlmTooltipImports],
	providers: [provideIcons({ lucidePencil })],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { '[class]': 'editing() ? "flex flex-col gap-2" : "flex min-h-7 items-center justify-between gap-4"' },
	templateUrl: './image-source-row.html',
})
export class ImageSourceRow {
	readonly imageId = input.required<number>();
	readonly source = input.required<string | null>();
	readonly edits = input.required<ImageEdits>();

	protected readonly thisPc = inject(SessionService).thisPc;
	private readonly phoneWidth = inject(PhoneWidth);
	protected readonly phone = this.phoneWidth.phone;
	protected readonly buttonSize = this.phoneWidth.buttonSize;
	protected readonly editing = linkedSignal<number, boolean>({ source: this.imageId, computation: () => false });
	protected readonly typed = linkedSignal<number, string>({ source: this.imageId, computation: () => '' });
	protected readonly error = linkedSignal<number, string | null>({ source: this.imageId, computation: () => null });
	protected readonly link = computed(() => sourceLink(this.source()));
	protected readonly shortLink = computed(() => this.link()?.replace(/^https?:\/\/(www\.)?/i, '') ?? '');

	private readonly injector = inject(Injector);
	private readonly field = viewChild<ElementRef<HTMLInputElement>>('field');
	private readonly edit = viewChild<string, ElementRef<HTMLButtonElement>>('edit', { read: ElementRef });

	protected start(): void {
		this.typed.set(this.source() ?? '');
		this.error.set(null);
		this.editing.set(true);
		this.focus(this.field);
	}

	protected cancel(event?: Event): void {
		event?.preventDefault();
		this.editing.set(false);
		this.focus(this.edit);
	}

	protected async save(event: Event): Promise<void> {
		event.preventDefault();
		const imageId = this.imageId();
		const refusal = await this.edits().setSource(this.typed().trim() || null);
		if (imageId !== this.imageId() || !this.editing()) return;
		this.error.set(refusal);
		if (refusal === null) this.cancel();
		else this.focus(this.field);
	}

	private focus(control: Signal<ElementRef<HTMLElement> | undefined>): void {
		afterNextRender(() => control()?.nativeElement.focus(), { injector: this.injector });
	}
}
