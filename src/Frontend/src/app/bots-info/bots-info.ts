import { Component, inject, OnInit } from '@angular/core';
import { Meta, Title } from '@angular/platform-browser';
import { RouterLink } from '@angular/router';
import { NavbarComponent } from '../shared/components/navbar/navbar';
import { FooterComponent } from '../shared/components/footer/footer';

@Component({
  selector: 'app-bots-info',
  imports: [RouterLink, NavbarComponent, FooterComponent],
  templateUrl: './bots-info.html',
  // Same page shell, sections, cards and callouts as the platform rules page.
  styleUrl: '../platform-rules/platform-rules.scss',
})
export class BotsInfoComponent implements OnInit {
  private readonly title = inject(Title);
  private readonly meta  = inject(Meta);

  ngOnInit(): void {
    this.title.setTitle('Ботовете в Свара.bg | Свара.bg');
    this.meta.updateTag({
      name: 'description',
      content: 'Кои са ботовете на официалните маси в Свара.bg, как играят, кога сядат и кога стават, за да направят място на играчите.',
    });
  }
}
