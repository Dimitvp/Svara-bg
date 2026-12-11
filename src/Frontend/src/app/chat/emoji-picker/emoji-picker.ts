import { Component, Output, EventEmitter, signal } from '@angular/core';
import { EMOJI_CATEGORIES, EmojiCategory } from './emoji-data';

@Component({
  selector: 'app-emoji-picker',
  standalone: true,
  imports: [],
  templateUrl: './emoji-picker.html',
  styleUrl: './emoji-picker.scss',
})
export class EmojiPickerComponent {
  @Output() emojiSelected = new EventEmitter<string>();

  readonly categories = EMOJI_CATEGORIES;
  readonly activeCategory = signal<EmojiCategory>(EMOJI_CATEGORIES[0]);
}
