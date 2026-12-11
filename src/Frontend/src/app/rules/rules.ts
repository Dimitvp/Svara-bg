import { Component, inject, OnInit } from '@angular/core';
import { Meta, Title } from '@angular/platform-browser';
import { RouterLink } from '@angular/router';
import { NavbarComponent } from '../shared/components/navbar/navbar';
import { FooterComponent } from '../shared/components/footer/footer';

@Component({
  selector: 'app-rules',
  imports: [RouterLink, NavbarComponent, FooterComponent],
  templateUrl: './rules.html',
  styleUrl: './rules.scss',
})
export class RulesComponent implements OnInit {
  private readonly title = inject(Title);
  private readonly meta  = inject(Meta);

  ngOnInit(): void {
    this.title.setTitle('Как се играе Свара — правила, комбинации, Чечак | Свара.bg');
    this.meta.updateTag({
      name: 'description',
      content: 'Пълните правила на българската Свара: тесте, Чечак, комбинации, залагане, светло, сварка и всички варианти — обяснени стъпка по стъпка.',
    });
  }
}
