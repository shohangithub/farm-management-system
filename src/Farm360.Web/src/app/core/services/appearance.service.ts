import { Injectable, signal } from '@angular/core';

const STORAGE_KEY = 'farm360-look';

/**
 * The app's look: "glass" (frosted panels over a soft moving background, the default) or "classic"
 * (plain white cards). The choice sits on <html> as the `glass` class — index.html sets it before the
 * first paint so there is no flash — and is remembered in this browser.
 */
@Injectable({ providedIn: 'root' })
export class AppearanceService {
  readonly glass = signal(readGlass());

  toggleGlass(): void {
    this.setGlass(!this.glass());
  }

  setGlass(on: boolean): void {
    this.glass.set(on);
    document.documentElement.classList.toggle('glass', on);
    try {
      localStorage.setItem(STORAGE_KEY, on ? 'glass' : 'classic');
    } catch {
      // Storage blocked: the look still changes for this visit.
    }
  }
}

function readGlass(): boolean {
  try {
    return localStorage.getItem(STORAGE_KEY) !== 'classic';
  } catch {
    return true;
  }
}
