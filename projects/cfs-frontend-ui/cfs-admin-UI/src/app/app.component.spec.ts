import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { AppComponent } from './app.component';
import { AuthService } from 'core/services/auth/auth.service';
import { MockAuthService } from 'shared/utility/test-mocks';

describe('AppComponent', () => {
  let component: AppComponent;
  let fixture: ComponentFixture<AppComponent>;

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [AppComponent],
      providers: [provideRouter([]), { provide: AuthService, useClass: MockAuthService }],
    }).compileComponents();

    fixture = TestBed.createComponent(AppComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
  });

  it('should create the app', () => {
    expect(component).toBeTruthy();
  });

  it('shows the redesigned session expired screen and triggers relogin on click', () => {
    const auth = TestBed.inject(AuthService) as unknown as MockAuthService & { sessionExpired: { set: (v: boolean) => void }; handleSessionLogout: () => void };
    auth.sessionExpired.set(true);
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    expect(el.querySelector('#session-modal-title')?.textContent?.trim()).toBe('Session Expired');
    expect(el.querySelector('.session-band')?.children.length).toBe(5);
    const btn = el.querySelector<HTMLButtonElement>('.btn-session-relogin')!;
    expect(btn.textContent).toContain('Sign In Again');
    const spy = vi.spyOn(auth, 'handleSessionLogout');
    btn.click();
    expect(spy).toHaveBeenCalledTimes(1);
  });
});
