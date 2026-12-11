import { Component, computed, input } from '@angular/core';
import { DecimalPipe } from '@angular/common';
import { TableStateDto } from '../../shared/models/game-state.model';

/** The table's rules in one line: entry, seats, the sevens variants, the buy-in cap. */
@Component({
  selector: 'app-table-rules-summary',
  imports: [DecimalPipe],
  templateUrl: './table-rules-summary.html',
  styleUrl: './table-rules-summary.scss',
})
export class TableRulesSummaryComponent {
  readonly table = input.required<TableStateDto>();

  readonly threeSevensScore = computed(() => {
    switch (this.table().threeSevensVariant) {
      case 'SevensBeat': return '34 т.';
      case 'AcesBeat':   return '32.5 т.';
      default:           return '21 т.';
    }
  });
}
