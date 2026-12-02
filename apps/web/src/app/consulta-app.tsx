"use client";

import { FormEvent, useEffect, useState } from "react";

type Client = { id: string; document: string; legalName: string };
type QueryResult = {
  ambiente?: string;
  chave?: string;
  cStat?: string;
  xMotivo?: string;
  documentos?: Array<{ nsu?: string | null; schema?: string | null; xml?: string }>;
};

const apiBase = (process.env.NEXT_PUBLIC_API_URL ?? "").replace(/\/$/, "");

function messageFrom(data: unknown, fallback: string) {
  if (data && typeof data === "object") {
    const item = data as { erro?: string; title?: string; detail?: string };
    return item.erro || item.title || item.detail || fallback;
  }
  return fallback;
}

export default function ConsultaApp() {
  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const [token, setToken] = useState("");
  const [clients, setClients] = useState<Client[]>([]);
  const [clientId, setClientId] = useState("");
  const [accessKey, setAccessKey] = useState("");
  const [certificate, setCertificate] = useState<File | null>(null);
  const [certificatePassword, setCertificatePassword] = useState("");
  const [notice, setNotice] = useState("");
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  const [result, setResult] = useState<QueryResult | null>(null);

  useEffect(() => {
    if (!token || !apiBase) return;
    let active = true;
    fetch(`${apiBase}/api/clients`, { headers: { Authorization: `Bearer ${token}` } })
      .then(async response => {
        if (!response.ok) throw new Error("Não foi possível carregar os clientes autorizados.");
        return response.json();
      })
      .then((items: Client[]) => {
        if (!active) return;
        setClients(items);
        setClientId(items[0]?.id ?? "");
      })
      .catch(reason => { if (active) setError(reason instanceof Error ? reason.message : "Falha ao carregar clientes."); });
    return () => { active = false; };
  }, [token]);

  async function login(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setError(""); setNotice(""); setBusy(true);
    try {
      if (!apiBase) throw new Error("A URL da API não está configurada.");
      const response = await fetch(`${apiBase}/api/auth/login`, {
        method: "POST", headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ email, password })
      });
      const data = await response.json().catch(() => null);
      if (!response.ok || !data?.token) throw new Error(messageFrom(data, "Não foi possível entrar. Confira suas credenciais."));
      setToken(data.token);
      setPassword("");
      setNotice("Login realizado. Carregando seus clientes autorizados…");
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : "Falha no login.");
    } finally { setBusy(false); }
  }

  async function consult(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setError(""); setNotice(""); setResult(null); setBusy(true);
    try {
      if (!apiBase) throw new Error("A URL da API não está configurada.");
      if (!clientId) throw new Error("Nenhum cliente autorizado está disponível para esta conta.");
      if (!certificate) throw new Error("Selecione o certificado A1 (.pfx ou .p12).");
      const form = new FormData();
      form.append("chave", accessKey);
      form.append("clienteId", clientId);
      form.append("certificado", certificate);
      form.append("senha", certificatePassword);
      const selected = clients.find(item => item.id === clientId);
      form.append("cnpjInteressado", (selected?.document ?? "").replace(/\D/g, ""));
      const response = await fetch(`${apiBase}/api/nfe/consultar-chave`, {
        method: "POST", headers: { Authorization: `Bearer ${token}` }, body: form
      });
      const data = await response.json().catch(() => null);
      if (!response.ok) throw new Error(messageFrom(data, "A consulta não foi concluída."));
      setResult(data as QueryResult);
      setNotice("Resposta recebida da API. Confira o status retornado pela SEFAZ.");
      setCertificate(null);
      setCertificatePassword("");
      const fileInput = document.getElementById("a1-file") as HTMLInputElement | null;
      if (fileInput) fileInput.value = "";
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : "Falha na consulta.");
    } finally { setBusy(false); }
  }

  function logout() {
    setToken(""); setClients([]); setClientId(""); setResult(null);
    setEmail(""); setPassword(""); setCertificate(null); setCertificatePassword("");
    setNotice(""); setError("");
  }

  return (
    <main className="shell">
      <header className="topbar">
        <a className="brand" href="#"><span className="brand-mark">W</span><span>WEB <b>TECH</b></span></a>
        <span className="secure"><span className="secure-dot" />Consulta fiscal protegida</span>
      </header>
      <section className="hero">
        <p className="eyebrow">CONSULTA FISCAL</p>
        <h1>Suas notas fiscais,<br /><span>em um só lugar.</span></h1>
        <p className="intro">Consulte NF-e com certificado A1 e autorização explícita do cliente.</p>

        {!token ? (
          <form className="panel" onSubmit={login}>
            <div className="panel-heading"><div><h2>Acessar sua conta</h2><p>Entre para consultar os clientes autorizados.</p></div><span className="step">LOGIN</span></div>
            <div className="field"><label htmlFor="email">E-mail</label><input id="email" type="email" autoComplete="username" required value={email} onChange={e => setEmail(e.target.value)} placeholder="voce@empresa.com" /></div>
            <div className="field spaced"><label htmlFor="password">Senha</label><input id="password" type="password" autoComplete="current-password" required value={password} onChange={e => setPassword(e.target.value)} /></div>
            <button className="submit active" type="submit" disabled={busy}>{busy ? "Entrando…" : "Entrar"} <span>→</span></button>
          </form>
        ) : (
          <div className="panel">
            <div className="panel-heading"><div><h2>Consultar NF-e</h2><p>Selecione um cliente autorizado e informe os dados da nota.</p></div><button className="link-button" type="button" onClick={logout}>Sair</button></div>
            <form onSubmit={consult}>
              <div className="field"><label htmlFor="client">Cliente autorizado</label><select id="client" required value={clientId} onChange={e => setClientId(e.target.value)}><option value="">Selecione…</option>{clients.map(client => <option key={client.id} value={client.id}>{client.legalName} — {client.document}</option>)}</select></div>
              <div className="field spaced"><label htmlFor="access-key">Chave de acesso (44 dígitos)</label><input id="access-key" inputMode="numeric" maxLength={44} minLength={44} required value={accessKey} onChange={e => setAccessKey(e.target.value.replace(/\D/g, "").slice(0, 44))} placeholder="Digite os 44 dígitos" /></div>
              <div className="field spaced"><label htmlFor="a1-file">Certificado digital A1 (.pfx ou .p12)</label><input id="a1-file" type="file" accept=".pfx,.p12,application/x-pkcs12" required onChange={e => setCertificate(e.target.files?.[0] ?? null)} /></div>
              <div className="field spaced"><label htmlFor="a1-password">Senha do certificado</label><input id="a1-password" type="password" autoComplete="off" required value={certificatePassword} onChange={e => setCertificatePassword(e.target.value)} /></div>
              <p className="privacy-note">O certificado e a senha são enviados à API para esta consulta e não são salvos pelo navegador. Use somente em dispositivo confiável.</p>
              <button className="submit active" type="submit" disabled={busy || clients.length === 0}>{busy ? "Consultando…" : "Consultar na SEFAZ"} <span>→</span></button>
            </form>
            {clients.length === 0 && <p className="notice">Nenhum cliente autorizado foi encontrado para esta conta.</p>}
          </div>
        )}

        {notice && <p className="feedback success" role="status">{notice}</p>}
        {error && <p className="feedback failure" role="alert">{error}</p>}
        {result && <section className="result-card" aria-live="polite"><p className="eyebrow">RETORNO DA CONSULTA</p><h2>cStat {result.cStat ?? "—"}</h2><p>{result.xMotivo ?? "A SEFAZ não informou um motivo."}</p><dl><div><dt>Ambiente</dt><dd>{result.ambiente ?? "—"}</dd></div><div><dt>Chave consultada</dt><dd>{result.chave ?? "—"}</dd></div><div><dt>Documentos retornados</dt><dd>{result.documentos?.length ?? 0}</dd></div></dl><p className="notice">A exibição ou disponibilização do XML/DANFE depende do documento retornado e das permissões aplicáveis.</p></section>}
        <div className="features"><div><span className="feature-icon">⌁</span><div><b>Consulta autorizada</b><p>Somente clientes concedidos à sua conta.</p></div></div><div><span className="feature-icon">↓</span><div><b>Retorno fiscal</b><p>Status e documentos conforme resposta da SEFAZ.</p></div></div></div>
      </section>
      <footer>Web Tech · Consulta de Notas <span>Certificados enviados somente durante a consulta</span></footer>
    </main>
  );
}
