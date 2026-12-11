import { ComponentFixture, TestBed } from '@angular/core/testing';
import { BetAmountStepperComponent } from './bet-amount-stepper';

describe('BetAmountStepperComponent', () => {
  let fixture: ComponentFixture<BetAmountStepperComponent>;

  function create(value: number, min: number, max: number, step: number, disabled = false) {
    fixture = TestBed.createComponent(BetAmountStepperComponent);
    fixture.componentRef.setInput('value', value);
    fixture.componentRef.setInput('min', min);
    fixture.componentRef.setInput('max', max);
    fixture.componentRef.setInput('step', step);
    fixture.componentRef.setInput('disabled', disabled);
    fixture.componentRef.setInput('label', 'Залог');
    fixture.detectChanges();
    return fixture.componentInstance;
  }

  const buttons = () => Array.from((fixture.nativeElement as HTMLElement).querySelectorAll('button'));

  it('steps by the given amount', () => {
    const stepper = create(50, 10, 490, 10);
    stepper.increase();
    expect(stepper.value()).toBe(60);
    stepper.decrease();
    stepper.decrease();
    expect(stepper.value()).toBe(40);
  });

  it('stops at the bounds instead of stepping past them', () => {
    const stepper = create(485, 10, 490, 10);
    stepper.increase();
    expect(stepper.value()).toBe(490);

    const low = create(15, 10, 490, 10);
    low.decrease();
    expect(low.value()).toBe(10);
  });

  it('disables − at the minimum and + at the maximum', () => {
    create(10, 10, 490, 10);
    expect(buttons().map(b => b.disabled)).toEqual([true, false]);

    create(490, 10, 490, 10);
    expect(buttons().map(b => b.disabled)).toEqual([false, true]);
  });

  it('disables both while an action is being sent', () => {
    create(50, 10, 490, 10, true);
    expect(buttons().map(b => b.disabled)).toEqual([true, true]);
  });
});
