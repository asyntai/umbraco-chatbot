import { UmbElementMixin } from '@umbraco-cms/backoffice/element-api';
import { UMB_AUTH_CONTEXT } from '@umbraco-cms/backoffice/auth';

const API = '/umbraco/management/api/v1/asyntai/';

const template = document.createElement('template');
template.innerHTML = `
<style>
  :host { display: block; padding: 20px; }
  .asyntai-wrap { max-width: 960px; }
  .asyntai-status { font-size: 14px; margin-bottom: 16px; }
  .status-connected { color: #008a20; font-weight: 600; }
  .status-disconnected { color: #a00; font-weight: 600; }
  .asyntai-card { max-width: 820px; margin: 20px 0; padding: 32px; border: 1px solid #e9e9eb; border-radius: 8px; background: #fff; text-align: center; }
  .asyntai-card-title { font-size: 20px; font-weight: 700; margin-bottom: 8px; color: #111; }
  .asyntai-card-text { font-size: 16px; margin-bottom: 16px; color: #555; }
  .asyntai-tip { margin-top: 16px; font-size: 14px; color: #555; }
  .asyntai-tip a { color: #111; text-decoration: underline; }
  .asyntai-share { max-width: 820px; margin: 0 0 20px; padding: 20px 24px; border: 1px solid #e9e9eb; border-radius: 8px; background: #fff; font-size: 14px; color: #333; }
  .asyntai-share label { display: flex; gap: 10px; align-items: flex-start; cursor: pointer; text-align: left; }
  .asyntai-share input { margin-top: 3px; }
  .asyntai-share .hint { color: #666; margin-top: 4px; }
  .asyntai-share .count { margin-top: 10px; color: #333; }
  .btn { display: inline-block; padding: 10px 20px; border: none; border-radius: 4px; font-size: 14px; cursor: pointer; text-decoration: none; }
  .btn-primary { background: #111; color: #fff; }
  .btn-primary:hover { background: #333; }
  .btn-primary[disabled] { opacity: .6; cursor: default; }
  .btn-secondary { background: #f3f3f5; color: #303033; margin-left: 8px; padding: 6px 12px; }
  .btn-secondary:hover { background: #e9e9eb; }
  .alert { padding: 12px 16px; margin-bottom: 16px; border-radius: 4px; font-size: 14px; display: none; }
  .alert-success { background-color: #d4edda; border-left: 4px solid #00a32a; color: #155724; display: block; }
  .alert-error { background-color: #f8d7da; border-left: 4px solid #d63638; color: #721c24; display: block; }
  h1 { font-size: 24px; font-weight: 700; margin-bottom: 20px; color: #111; }
</style>
<div class="asyntai-wrap">
  <h1>Asyntai AI Chatbot</h1>
  <p class="asyntai-status">
    Status: <span id="status-text" class="status-disconnected">Not connected</span>
    <span id="account-email"></span>
    <button id="reset-btn" class="btn btn-secondary" style="display:none;">Disconnect</button>
  </p>
  <div id="alert" class="alert"></div>
  <div class="asyntai-share">
    <label>
      <input type="checkbox" id="share-box" checked>
      <span>
        <strong>Share my published pages with the chatbot</strong>
        <div class="hint">The chatbot reads your published pages directly, so its answers stay up to date. Unpublished and members-only pages are never shared.</div>
      </span>
    </label>
    <div id="share-count" class="count" style="display:none;"></div>
  </div>
  <div id="connected-box" style="display:none;">
    <div class="asyntai-card">
      <div class="asyntai-card-title">Asyntai is now enabled</div>
      <div class="asyntai-card-text">Set up your AI chatbot, review chat logs and more:</div>
      <a id="panel-link" class="btn btn-primary" href="https://asyntai.com/dashboard" target="_blank" rel="noopener">Open Asyntai Panel</a>
      <div class="asyntai-tip">
        <strong>Tip:</strong> If you want to change how the AI answers, please <a id="setup-link" href="https://asyntai.com/dashboard#setup" target="_blank" rel="noopener">go here</a>.
      </div>
    </div>
  </div>
  <div id="connect-box">
    <div class="asyntai-card">
      <div class="asyntai-card-text">Create a free Asyntai account or sign in to enable the chatbot</div>
      <button id="connect-btn" class="btn btn-primary">Get started</button>
    </div>
  </div>
</div>
`;

export default class AsyntaiDashboard extends UmbElementMixin(HTMLElement) {
  #auth;
  #authReady;
  #polling = 0;

  constructor() {
    super();
    this.attachShadow({ mode: 'open' });
    this.shadowRoot.appendChild(template.content.cloneNode(true));
    this.state = { connected: false, accountEmail: '', sharing: false, hasToken: false };
    this.#authReady = new Promise((resolve) => {
      this.consumeContext(UMB_AUTH_CONTEXT, (context) => {
        this.#auth = context;
        resolve();
      });
    });
  }

  connectedCallback() {
    super.connectedCallback?.();
    this.$('connect-btn').addEventListener('click', () => this.connect());
    this.$('reset-btn').addEventListener('click', () => this.disconnect());
    this.$('share-box').addEventListener('change', (e) => this.toggleShare(e.target.checked));
    this.load();
  }

  disconnectedCallback() {
    super.disconnectedCallback?.();
    this.#polling++;
  }

  $(id) { return this.shadowRoot.getElementById(id); }

  async api(path, method = 'GET', body = undefined) {
    await this.#authReady;
    const config = this.#auth.getOpenApiConfiguration ? this.#auth.getOpenApiConfiguration() : {};
    const token = await this.#auth.getLatestToken();
    const headers = { Authorization: 'Bearer ' + token };
    if (body !== undefined) headers['Content-Type'] = 'application/json';
    const response = await fetch(API + path, {
      method,
      headers,
      credentials: config.credentials || 'same-origin',
      body: body === undefined ? undefined : JSON.stringify(body),
    });
    let json = null;
    try { json = await response.json(); } catch (e) { json = null; }
    if (!response.ok) {
      throw new Error((json && (json.error || json.detail || json.title)) || ('HTTP ' + response.status));
    }
    return json || {};
  }

  async load() {
    try {
      const data = await this.api('settings');
      this.state = data;
      if (data.dashboardUrl) {
        this.$('panel-link').href = data.dashboardUrl;
        this.$('setup-link').href = data.dashboardUrl + '#setup';
      }
      this.render();
      if (data.connected && data.sharing) this.loadStatus();
    } catch (error) {
      this.showAlert('Failed to load settings: ' + error.message, false);
    }
  }

  async loadStatus() {
    try {
      const data = await this.api('status');
      const box = this.$('share-count');
      if (!data.hasSync || !this.state.sharing) { box.style.display = 'none'; return; }
      let text = 'Pages shared: ' + data.syncCount + ' items';
      if (data.syncStatus === 'running' || data.syncStatus === 'pending') text = 'Reading your pages...';
      else if (data.syncStatus === 'failed' && data.syncError) text = 'Last read failed: ' + data.syncError;
      box.textContent = text;
      box.style.display = 'block';
    } catch (e) { /* the count is optional */ }
  }

  render() {
    const s = this.state;
    const statusText = this.$('status-text');
    this.$('share-box').checked = s.connected ? !!s.sharing : this.$('share-box').checked;
    if (s.connected) {
      statusText.textContent = 'Connected';
      statusText.className = 'status-connected';
      this.$('account-email').textContent = s.accountEmail ? ' as ' + s.accountEmail : '';
      this.$('reset-btn').style.display = 'inline-block';
      this.$('connected-box').style.display = 'block';
      this.$('connect-box').style.display = 'none';
    } else {
      statusText.textContent = 'Not connected';
      statusText.className = 'status-disconnected';
      this.$('account-email').textContent = '';
      this.$('reset-btn').style.display = 'none';
      this.$('connected-box').style.display = 'none';
      this.$('connect-box').style.display = 'block';
      this.$('share-count').style.display = 'none';
    }
  }

  showAlert(message, success) {
    const alert = this.$('alert');
    alert.textContent = message;
    alert.className = 'alert ' + (success ? 'alert-success' : 'alert-error');
  }

  async connect() {
    const button = this.$('connect-btn');
    // The window opens at once, inside the click, so a popup blocker lets it
    // through. Its address is set when the server answers.
    const w = 800, h = 720;
    const y = window.top.outerHeight / 2 + window.top.screenY - (h / 2);
    const x = window.top.outerWidth / 2 + window.top.screenX - (w / 2);
    const popup = window.open('about:blank', 'asyntai_connect', 'toolbar=no,location=no,status=no,menubar=no,scrollbars=yes,resizable=yes,width=' + w + ',height=' + h + ',top=' + y + ',left=' + x);
    button.disabled = true;
    try {
      const data = await this.api('prepare', 'POST', { share: this.$('share-box').checked, origin: window.location.origin });
      if (popup && !popup.closed) {
        popup.location.href = data.url;
      } else {
        this.showAlert('Popup blocked. Please allow popups for this site and press Get started again.', false);
        return;
      }
      this.showAlert('Finish the sign-in in the new window. This page updates by itself.', true);
      this.poll(data.state);
    } catch (error) {
      if (popup && !popup.closed) popup.close();
      this.showAlert(error.message, false);
    } finally {
      button.disabled = false;
    }
  }

  poll(state) {
    const run = ++this.#polling;
    let attempts = 0;
    const tick = async () => {
      if (run !== this.#polling) return;
      if (attempts++ > 400) { this.showAlert('The sign-in took too long. Please press Get started again.', false); return; }
      try {
        const data = await this.api('poll', 'POST', { state });
        if (data.ready) {
          this.showAlert('Asyntai connected. Chatbot enabled on all pages.', true);
          await this.load();
          setTimeout(() => this.loadStatus(), 4000);
          return;
        }
      } catch (error) {
        this.showAlert(error.message, false);
        return;
      }
      setTimeout(tick, 1500);
    };
    setTimeout(tick, 1500);
  }

  async toggleShare(on) {
    if (!this.state.connected) return;
    try {
      const data = await this.api('share', 'POST', { enabled: on });
      if (data.needsConnect) {
        this.showAlert('To share your pages, press Disconnect and then Get started once more. Your chatbot settings stay as they are.', false);
        this.$('share-box').checked = false;
        return;
      }
      this.state.sharing = !!data.enabled;
      this.showAlert(on ? 'Page sharing is on. The chatbot reads your pages within a day.' : 'Page sharing is off.', true);
      if (on) this.loadStatus(); else this.$('share-count').style.display = 'none';
    } catch (error) {
      this.$('share-box').checked = !on;
      this.showAlert('Could not save: ' + error.message, false);
    }
  }

  async disconnect() {
    if (!confirm('Disconnect this site from Asyntai? The chatbot disappears from your pages.')) return;
    try {
      await this.api('disconnect', 'POST', {});
      this.#polling++;
      this.state = { connected: false, accountEmail: '', sharing: false, hasToken: false };
      this.$('share-box').checked = true;
      this.render();
      this.showAlert('Disconnected.', true);
    } catch (error) {
      this.showAlert('Disconnect failed: ' + error.message, false);
    }
  }
}

customElements.define('asyntai-dashboard', AsyntaiDashboard);
