/** Tải Google Identity Services rồi vẽ nút đăng nhập vào phần tử cho trước. */
export function renderGoogleButton(
  target: HTMLElement,
  clientId: string,
  done: (credential: string) => void,
) {
  const render = () => {
    const id = (window as any).google.accounts.id;
    id.initialize({ client_id: clientId, callback: (r: { credential: string }) => done(r.credential) });
    id.renderButton(target, { theme: 'outline', size: 'large', text: 'continue_with', locale: 'vi' });
  };
  if ((window as any).google?.accounts) return render();

  const script = document.createElement('script');
  script.src = 'https://accounts.google.com/gsi/client';
  script.onload = render;
  document.head.appendChild(script);
}
