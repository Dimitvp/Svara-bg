import { Component, inject, OnInit } from '@angular/core';
import { Meta, Title } from '@angular/platform-browser';
import { RouterLink } from '@angular/router';
import { NavbarComponent } from '../shared/components/navbar/navbar';
import { FooterComponent } from '../shared/components/footer/footer';

@Component({
  selector: 'app-platform-rules',
  imports: [RouterLink, NavbarComponent, FooterComponent],
  templateUrl: './platform-rules.html',
  styleUrl: './platform-rules.scss',
})
export class PlatformRulesComponent implements OnInit {
  private readonly title = inject(Title);
  private readonly meta  = inject(Meta);

  ngOnInit(): void {
    this.title.setTitle('Правила на платформата | Свара.bg');
    this.meta.updateTag({
      name: 'description',
      content: 'Виртуални стотинки, зареждане на баланс, поведение на масата и условия за ползване на Свара.bg — безплатна игрална платформа без реални залози.',
    });
  }
}
