import { ChangeDetectionStrategy, Component } from '@angular/core';

/**
 * The glass look's backdrop: a soft colour field with slowly drifting light (violet, sky, amber, rose),
 * a faint light sweep and fine grain, so the frosted panels have something to blur. Fixed behind the app,
 * decorative only. It stops moving for people who ask for reduced motion and is hidden in print.
 */
@Component({
  selector: 'app-ambient-background',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { 'aria-hidden': 'true', class: 'ambient' },
  styles: [`
    :host {
      position: fixed;
      inset: 0;
      z-index: 0;
      overflow: hidden;
      pointer-events: none;
      background:
        radial-gradient(120% 90% at 0% 0%, #e9e2ff 0%, transparent 60%),
        radial-gradient(100% 80% at 100% 100%, #ffe8d9 0%, transparent 55%),
        linear-gradient(135deg, #efe9ff 0%, #e3ecff 45%, #fde7f3 100%);
    }
    :host-context(.dark) {
      background:
        radial-gradient(120% 90% at 0% 0%, #1a1440 0%, transparent 60%),
        radial-gradient(100% 80% at 100% 100%, #1d1230 0%, transparent 55%),
        linear-gradient(135deg, #0b0c1a 0%, #0d1024 50%, #120c1f 100%);
    }

    .blob {
      position: absolute;
      border-radius: 9999px;
      filter: blur(60px);
      opacity: .85;
      will-change: transform;
    }
    :host-context(.dark) .blob { opacity: .45; }

    .b1 { width: 46vmax; height: 46vmax; left: -12vmax; top: -14vmax; background: radial-gradient(circle at 35% 35%, #a78bfa, #7c3aed 60%, transparent 70%); animation: drift1 38s ease-in-out infinite alternate; }
    .b2 { width: 40vmax; height: 40vmax; right: -10vmax; top: -8vmax; background: radial-gradient(circle at 50% 50%, #7dd3fc, #38bdf8 55%, transparent 70%); animation: drift2 44s ease-in-out infinite alternate; }
    .b3 { width: 38vmax; height: 38vmax; right: 8vmax; bottom: -16vmax; background: radial-gradient(circle at 50% 50%, #fcd34d, #fb923c 55%, transparent 70%); opacity: .6; animation: drift3 50s ease-in-out infinite alternate; }
    .b4 { width: 34vmax; height: 34vmax; left: 10vmax; bottom: -14vmax; background: radial-gradient(circle at 50% 50%, #f9a8d4, #e879f9 55%, transparent 70%); opacity: .65; animation: drift4 42s ease-in-out infinite alternate; }
    :host-context(.dark) .b3 { opacity: .3; }
    :host-context(.dark) .b4 { opacity: .38; }

    /* A slow diagonal light sweep, like sun across glass. */
    .sheen {
      position: absolute;
      inset: -50%;
      background: linear-gradient(115deg, transparent 40%, rgba(255,255,255,.35) 50%, transparent 60%);
      animation: sweep 18s ease-in-out infinite;
      mix-blend-mode: soft-light;
    }
    :host-context(.dark) .sheen { background: linear-gradient(115deg, transparent 42%, rgba(167,139,250,.10) 50%, transparent 58%); mix-blend-mode: screen; }

    /* Fine film grain keeps the large gradients from banding. */
    .grain {
      position: absolute;
      inset: 0;
      opacity: .05;
      background-image: url("data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' width='160' height='160'%3E%3Cfilter id='n'%3E%3CfeTurbulence type='fractalNoise' baseFrequency='.9' numOctaves='2' stitchTiles='stitch'/%3E%3C/filter%3E%3Crect width='100%25' height='100%25' filter='url(%23n)'/%3E%3C/svg%3E");
    }
    :host-context(.dark) .grain { opacity: .07; }

    @keyframes drift1 { to { transform: translate(14vmax, 10vmax) scale(1.12); } }
    @keyframes drift2 { to { transform: translate(-12vmax, 14vmax) scale(.9); } }
    @keyframes drift3 { to { transform: translate(-16vmax, -8vmax) scale(1.1); } }
    @keyframes drift4 { to { transform: translate(12vmax, -10vmax) scale(.92); } }
    @keyframes sweep { 0%, 100% { transform: translateX(-30%); } 50% { transform: translateX(30%); } }

    @media (max-width: 768px) {
      .blob { filter: blur(50px); }
      .sheen { display: none; }
    }
    @media (prefers-reduced-motion: reduce) {
      .blob, .sheen { animation: none; }
    }
    @media print { :host { display: none; } }
  `],
  template: `
    <div class="blob b1"></div>
    <div class="blob b2"></div>
    <div class="blob b3"></div>
    <div class="blob b4"></div>
    <div class="sheen"></div>
    <div class="grain"></div>
  `,
})
export class AmbientBackgroundComponent {}
