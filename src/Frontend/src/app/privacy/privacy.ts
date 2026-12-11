import { Component, inject, OnInit } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Meta, Title } from '@angular/platform-browser';
import { NavbarComponent } from '../shared/components/navbar/navbar';
import { FooterComponent } from '../shared/components/footer/footer';

@Component({
  selector: 'app-privacy',
  imports: [RouterLink, NavbarComponent, FooterComponent],
  templateUrl: './privacy.html',
  styleUrl: './privacy.scss',
})
export class PrivacyComponent implements OnInit {
  private readonly title = inject(Title);
  private readonly meta  = inject(Meta);

  ngOnInit(): void {
    this.title.setTitle('Политика за поверителност | Свара.bg');
    this.meta.updateTag({
      name: 'description',
      content: 'Какви данни събира Свара.bg, защо, колко дълго се пазят и какви права имаш по GDPR.',
    });
  }
}
