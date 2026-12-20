import { TestBed } from '@angular/core/testing';
import { provideHttpClient, withXhr } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { provideTaiga } from '@taiga-ui/core';
import { AppComponent } from './app.component';
import { AppVersionService } from './app-version.service';

describe('AppComponent', () => {
  beforeAll(() => {
    Object.defineProperty(window, 'matchMedia', {
      writable: true,
      value: (query: string) => ({
        matches: false,
        media: query,
        onchange: null,
        addListener: vi.fn(),
        removeListener: vi.fn(),
        addEventListener: vi.fn(),
        removeEventListener: vi.fn(),
        dispatchEvent: vi.fn(),
      }),
    });
  });

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [AppComponent],
      providers: [
        provideTaiga(),
        provideHttpClient(withXhr()),
        provideHttpClientTesting(),
        provideRouter([]),
        {
          provide: AppVersionService,
          useValue: {
            getVersion: () => of('test')
          }
        }
      ]
    }).compileComponents();
  });

  it('should create the app', () => {
    const fixture = TestBed.createComponent(AppComponent);
    const app = fixture.componentInstance;
    expect(app).toBeTruthy();
  });

  it('should switch the tuiTheme attribute when toggling the theme', () => {
    const fixture = TestBed.createComponent(AppComponent);
    fixture.detectChanges();

    const root = fixture.nativeElement.querySelector('tui-root');
    expect(root.getAttribute('tuiTheme')).toBeNull();

    fixture.componentInstance.toggleTheme();
    fixture.detectChanges();
    expect(root.getAttribute('tuiTheme')).toBe('dark');

    fixture.componentInstance.toggleTheme();
    fixture.detectChanges();
    expect(root.getAttribute('tuiTheme')).toBeNull();
  });

  it(`should have the 'budget-client' title`, () => {
    const fixture = TestBed.createComponent(AppComponent);
    const app = fixture.componentInstance;
    expect(app.title).toEqual('budget-client');
  });

  it('should render application logo', () => {
    const fixture = TestBed.createComponent(AppComponent);
    fixture.detectChanges();
    const compiled = fixture.nativeElement as HTMLElement;
    expect(compiled.textContent).toContain('The Budget.');
  });
});
