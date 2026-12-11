import { Component, input, output } from '@angular/core';

/**
 * A panel that slides up from the bottom of a phone screen over a dimmed backdrop. The caller
 * decides when it is shown and projects its content. Tapping the backdrop or ✕ asks to close.
 */
@Component({
  selector: 'app-mobile-sheet',
  templateUrl: './mobile-sheet.html',
  styleUrl: './mobile-sheet.scss',
  host: { '(document:keydown.escape)': 'closed.emit()' },
})
export class MobileSheetComponent {
  readonly title  = input.required<string>();
  readonly closed = output<void>();
}
