import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { throwError } from 'rxjs';
import { vi } from 'vitest';
import { LoginComponent } from './login.component';
import { AuthService } from 'core/services/auth/auth.service';
import { MockAuthService } from 'shared/utility/test-mocks';

describe('LoginComponent', () => {
  let component: LoginComponent;
  let fixture: ComponentFixture<LoginComponent>;

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [LoginComponent],
      providers: [provideRouter([]), { provide: AuthService, useClass: MockAuthService }],
    }).compileComponents();

    fixture = TestBed.createComponent(LoginComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
  });

  it('should create', () => {
    expect(component).toBeTruthy();
  });

  const failLogin = async (err: unknown) => {
    vi.spyOn(TestBed.inject(AuthService), 'login').mockReturnValue(throwError(() => err));
    component.form.setValue({ userName: 'a@b.com', password: 'secret1', rememberMe: true });
    await component.submit();
    fixture.detectChanges();
    return fixture.nativeElement.querySelector('.alert') as HTMLElement;
  };

  it.each([0, 500, 502, 503, 504])('shows a server problem (%i) in the yellow box, without its technical text', async (status) => {
    const box = await failLogin({ status, error: { detail: 'SqlException: timeout' } });
    expect(box.classList).toContain('server');
    expect(box.textContent).toContain('under maintenance');
    expect(box.textContent).not.toContain('SqlException');
  });

  it('keeps a wrong password in the red box, also right after a server problem', async () => {
    await failLogin({ status: 503 });
    const box = await failLogin({ status: 401 });
    expect(box.classList).not.toContain('server');
    expect(box.textContent).toContain('Invalid email');
  });
});
