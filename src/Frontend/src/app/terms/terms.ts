import { Component, inject, OnInit } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Meta, Title } from '@angular/platform-browser';
import { NavbarComponent } from '../shared/components/navbar/navbar';
import { FooterComponent } from '../shared/components/footer/footer';

@Component({
  selector: 'app-terms',
  imports: [RouterLink, NavbarComponent, FooterComponent],
  templateUrl: './terms.html',
  styleUrl: './terms.scss',
})
export class TermsComponent implements OnInit {
  private readonly title = inject(Title);
  private readonly meta  = inject(Meta);

  ngOnInit(): void {
    this.title.setTitle('Общи условия | Свара.bg');
    this.meta.updateTag({
      name: 'description',
      content: 'Общи условия за ползване на Свара.bg — безплатна платформа с виртуални стотинки, без реални залози, само за лица над 18 години.',
    });
  }
}
