import { Component } from '@angular/core';
import { RouterOutlet } from '@angular/router';
import { HeaderComponent } from '../header/header.component';

@Component({
  selector: 'app-main-layout',
  imports: [HeaderComponent, RouterOutlet],
  template: '<app-header /><main><router-outlet /></main>',
  styles: `
    :host { display: grid; grid-template-columns: 15rem minmax(0, 1fr); min-height: 100vh; }
    @media (max-width: 768px) { :host { display: block; } }
  `,
})
export class MainLayoutComponent {}
