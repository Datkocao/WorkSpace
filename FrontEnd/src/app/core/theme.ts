import { signal } from '@angular/core';

const saved = () => {
  try { return localStorage.getItem('theme') === 'dark'; } catch { return false; }
};

export const dark = signal(saved());

export function applyTheme(value = dark()) {
  dark.set(value);
  document.documentElement.dataset['theme'] = value ? 'dark' : 'light';
  try { localStorage.setItem('theme', value ? 'dark' : 'light'); } catch { /* không lưu được thì thôi */ }
}
