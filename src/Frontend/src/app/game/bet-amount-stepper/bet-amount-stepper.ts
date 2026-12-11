import { Component, computed, input, model } from '@angular/core';

/**
 * − amount + for a bet, for touch screens: a number field would open the phone's keyboard over
 * half the screen. Steps stay inside min..max, which come from the server.
 */
@Component({
  selector: 'app-bet-amount-stepper',
  templateUrl: './bet-amount-stepper.html',
  styleUrl: './bet-amount-stepper.scss',
})
export class BetAmountStepperComponent {
  readonly value    = model.required<number>();
  readonly min      = input.required<number>();
  readonly max      = input.required<number>();
  readonly step     = input.required<number>();
  readonly disabled = input(false);
  readonly label    = input.required<string>();

  readonly canDecrease = computed(() => !this.disabled() && this.value() > this.min());
  readonly canIncrease = computed(() => !this.disabled() && this.value() < this.max());

  decrease(): void { this.value.set(Math.max(this.min(), this.value() - this.step())); }
  increase(): void { this.value.set(Math.min(this.max(), this.value() + this.step())); }
}
