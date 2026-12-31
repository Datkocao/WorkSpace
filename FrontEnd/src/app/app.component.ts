import { Component } from '@angular/core';
import { RouterOutlet } from '@angular/router';
import { applyTheme } from './core/theme';

@Component({
  selector: 'app-root',
  imports: [RouterOutlet],
  template: '<router-outlet />',
})
export class AppComponent {
  constructor() {
    applyTheme();
  }
}
