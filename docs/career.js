'use strict';
const CAREER_API = 'https://jobradar-api-rgcy.onrender.com';
const careerToken = localStorage.getItem('jobradar_token');
const byId = id => document.getElementById(id);
const statusNode = byId('career-status');
const list = v => v.split(',').map(x => x.trim()).filter(Boolean);
const setStatus = text => { if (statusNode) statusNode.textContent = text; };
const escapeText = value => String(value ?? '');

function safeExternalUrl(raw) {
  try {
    const parsed = new URL(String(raw || ''));
    return parsed.protocol === 'https:' || parsed.protocol === 'http:' ? parsed.href : '#';
  } catch {
    return '#';
  }
}

if (!careerToken) byId('login-needed').hidden = false;
else { byId('career-app').hidden = false; loadProfile(); }

async function api(path, options = {}) {
  const response = await fetch(`${CAREER_API}/api/career${path}`, {
    ...options,
    headers: { 'Content-Type': 'application/json', Authorization: `Bearer ${careerToken}`, ...(options.headers || {}) }
  });
  const body = response.status === 204 ? null : await response.json().catch(() => null);
  if (!response.ok) throw new Error(body?.error || body?.detail || `Falha (${response.status})`);
  return body;
}

function fillProfile(p) {
  byId('headline').value = p.headline || '';
  byId('skills').value = (p.skills || []).join(', ');
  byId('roles').value = (p.preferredRoles || []).join(', ');
  byId('locations').value = (p.preferredLocations || []).join(', ');
  byId('work-mode').value = p.workMode || 'any';
  byId('employment').value = p.employmentType || 'any';
  byId('minimum-salary').value = p.minimumSalary ?? '';
  byId('currency').value = p.salaryCurrency || 'USD';
}

async function loadProfile() {
  try { fillProfile(await api('/profile')); }
  catch (e) { setStatus(e.message); }
}

byId('profile-form').addEventListener('submit', async e => {
  e.preventDefault();
  const btn = byId('save-profile-btn');
  if (btn.disabled) return;
  btn.disabled = true;
  setStatus('Salvando perfil...');
  try {
    const profile = await api('/profile', {
      method: 'PUT',
      body: JSON.stringify({
        headline: byId('headline').value,
        skills: list(byId('skills').value),
        preferredRoles: list(byId('roles').value),
        preferredLocations: list(byId('locations').value),
        workMode: byId('work-mode').value,
        employmentType: byId('employment').value,
        minimumSalary: byId('minimum-salary').value ? Number(byId('minimum-salary').value) : null,
        salaryCurrency: byId('currency').value
      })
    });
    fillProfile(profile);
    setStatus('Perfil salvo. Você pode atualizar as recomendações.');
  } catch (err) {
    setStatus(err.message);
  } finally {
    btn.disabled = false;
  }
});

byId('resume-file').addEventListener('change', async e => {
  const file = e.target.files?.[0];
  if (!file) return;
  if (file.size > 5 * 1024 * 1024) {
    setStatus('O arquivo deve ter no máximo 5 MiB.');
    e.target.value = '';
    return;
  }
  const extension = file.name.split('.').pop()?.toLowerCase();
  if (['txt', 'md'].includes(extension)) byId('resume-text').value = await file.text();
  setStatus(`Arquivo selecionado: ${file.name}. O documento será analisado sem ser salvo.`);
});

async function uploadResume(file) {
  const form = new FormData();
  form.append('file', file);
  const response = await fetch(`${CAREER_API}/api/career/resume/upload`, {
    method: 'POST',
    headers: { Authorization: `Bearer ${careerToken}` },
    body: form
  });
  const body = await response.json().catch(() => null);
  if (!response.ok) throw new Error(body?.error || body?.detail || `Falha (${response.status})`);
  return body;
}

byId('analyze-resume').addEventListener('click', async () => {
  const btn = byId('analyze-resume');
  if (btn.disabled) return;
  const file = byId('resume-file').files?.[0];
  const text = byId('resume-text').value.trim();
  if (!file && !text) {
    setStatus('Cole o texto do currículo ou selecione um arquivo PDF, DOCX, TXT ou MD.');
    return;
  }
  btn.disabled = true;
  setStatus('Analisando competências...');
  try {
    const result = file
      ? await uploadResume(file)
      : await api('/resume/analyze', { method: 'POST', body: JSON.stringify({ text }) });
    fillProfile(result.profile);
    setStatus(`Sugestões: ${result.detectedSkills.length} competências e ${result.roleSuggestions.length} cargos encontrados. Revise e salve seu perfil.`);
  } catch (e) {
    setStatus(e.message);
  } finally {
    btn.disabled = false;
  }
});

byId('import-url-form')?.addEventListener('submit', async e => {
  e.preventDefault();
  const btn = byId('import-url-btn');
  const input = byId('external-job-url');
  const track = Boolean(byId('import-track-check')?.checked);
  if (!btn || !input || btn.disabled) return;

  const url = input.value.trim();
  if (!url) {
    setStatus('Informe a URL HTTPS pública da vaga.');
    return;
  }

  btn.disabled = true;
  setStatus('Consultando página da vaga e calculando Gap Analysis...');
  try {
    const data = await api('/jobs/import-url', {
      method: 'POST',
      body: JSON.stringify({ url, trackApplication: track })
    });
    const container = byId('imported-job-result');
    container.replaceChildren(buildMatchCard({
      ...data.job,
      ...data.match,
      applied: data.tracked
    }));
    setStatus(data.message || 'Vaga analisada com sucesso.');
  } catch (err) {
    // Preserva o valor digitado no input para o usuário corrigir em caso de erro 400/422.
    setStatus(err.message);
  } finally {
    btn.disabled = false;
  }
});

byId('find-matches').addEventListener('click', async () => {
  const btn = byId('find-matches');
  if (btn.disabled) return;
  btn.disabled = true;
  setStatus('Buscando vagas compatíveis e calculando Gap Analysis...');
  try {
    const result = await api('/matches?limit=50');
    renderMatches(result.matches);
    setStatus(`${result.matches.length} recomendações encontradas (${result.matching || 'gap-analysis-v2'}).`);
  } catch (e) {
    setStatus(e.message);
  } finally {
    btn.disabled = false;
  }
});

function buildSkillChips(matchedSkills, missingSkills) {
  const row = document.createElement('div');
  row.className = 'chip-row';
  for (const s of (matchedSkills || [])) {
    const chip = document.createElement('span');
    chip.className = 'skill-chip ok';
    chip.textContent = `✓ ${s}`;
    row.append(chip);
  }
  for (const s of (missingSkills || [])) {
    const chip = document.createElement('span');
    chip.className = 'skill-chip gap';
    chip.textContent = `Gap: ${s}`;
    row.append(chip);
  }
  return row;
}

function buildApplicationKitNode(kit) {
  if (!kit) return null;
  const details = document.createElement('details');
  details.className = 'app-kit';
  const summary = document.createElement('summary');
  summary.textContent = 'Kit de preparação para esta candidatura (pontos fortes, lacunas e checklist)';
  details.append(summary);

  const appendList = (heading, items) => {
    if (!items?.length) return;
    const h4 = document.createElement('h4');
    h4.textContent = heading;
    const ul = document.createElement('ul');
    for (const item of items) {
      const li = document.createElement('li');
      li.textContent = escapeText(item);
      ul.append(li);
    }
    details.append(h4, ul);
  };

  appendList('O que destacar do seu perfil', kit.highlights);
  appendList('Lacunas técnicas para revisar', kit.gapsToReview);
  appendList('Checklist de envio consciente', kit.checklist);
  return details;
}

function buildMatchCard(m) {
  const card = document.createElement('article');
  card.className = 'match-card';

  const top = document.createElement('div');
  top.className = 'match-top';
  const score = document.createElement('span');
  score.className = 'match-score';
  score.textContent = `${m.score ?? 0}% compatível`;
  const published = document.createElement('span');
  published.className = 'muted';
  published.textContent = m.publishedAt ? new Date(m.publishedAt).toLocaleDateString('pt-BR') : '';
  top.append(score, published);

  const title = document.createElement('h3');
  title.textContent = escapeText(m.title);
  const company = document.createElement('p');
  company.textContent = `${m.company} · ${m.location} · ${m.source}`;

  card.append(top, title, company);

  if ((m.matchedSkills && m.matchedSkills.length) || (m.missingSkills && m.missingSkills.length)) {
    card.append(buildSkillChips(m.matchedSkills, m.missingSkills));
  }

  const reasons = document.createElement('p');
  reasons.className = 'match-tags';
  reasons.textContent = (m.reasons || []).join(' · ');
  card.append(reasons);

  const kitNode = buildApplicationKitNode(m.applicationKit);
  if (kitNode) card.append(kitNode);

  const action = document.createElement('div');
  action.className = 'match-tools';
  const link = document.createElement('a');
  link.href = safeExternalUrl(m.url);
  link.target = '_blank';
  link.rel = 'noopener noreferrer';
  link.textContent = 'Ver vaga oficial';
  action.append(link);

  if (m.applied) {
    const done = document.createElement('span');
    done.className = 'muted';
    done.textContent = 'Já está no seu acompanhamento';
    action.append(done);
  } else {
    const button = document.createElement('button');
    button.type = 'button';
    button.className = 'btn-outline';
    button.textContent = 'Acompanhar candidatura';
    button.addEventListener('click', async () => {
      if (button.disabled) return;
      button.disabled = true;
      try {
        await api(`/applications/${m.id}`, { method: 'POST' });
        button.textContent = 'Adicionada ao acompanhamento';
        setStatus('Registro criado. A candidatura ainda não foi enviada: conclua no site da empresa e atualize o status depois.');
      } catch (e) {
        button.disabled = false;
        setStatus(e.message);
      }
    });
    action.append(button);
  }

  card.append(action);
  return card;
}

function renderMatches(matches) {
  const root = byId('matches-list');
  root.replaceChildren();
  if (!matches?.length) {
    root.textContent = 'Ainda não encontramos compatibilidades. Revise suas competências e cargos desejados.';
    return;
  }
  for (const m of matches) root.append(buildMatchCard(m));
}

async function loadApplications() {
  setStatus('Carregando candidaturas...');
  try {
    const apps = await api('/applications');
    const root = byId('applications-list');
    root.replaceChildren();
    if (!apps.length) {
      root.textContent = 'Nenhuma candidatura acompanhada ainda.';
      setStatus('');
      return;
    }
    for (const item of apps) {
      const card = document.createElement('article');
      card.className = 'match-card';
      const title = document.createElement('h3');
      title.textContent = `${item.job.title} — ${item.job.company}`;
      const link = document.createElement('a');
      link.href = safeExternalUrl(item.job.url);
      link.target = '_blank';
      link.rel = 'noopener noreferrer';
      link.textContent = 'Abrir vaga';
      const tools = document.createElement('div');
      tools.className = 'match-tools';
      const select = document.createElement('select');
      for (const [value, label] of [
        ['planned', 'Planejada'],
        ['applied', 'Candidatei-me'],
        ['interview', 'Entrevista'],
        ['offer', 'Oferta'],
        ['rejected', 'Recusada'],
        ['withdrawn', 'Retirada']
      ]) {
        const option = document.createElement('option');
        option.value = value;
        option.textContent = label;
        option.selected = item.status === value;
        select.append(option);
      }
      const notes = document.createElement('input');
      notes.placeholder = 'Nota (opcional)';
      notes.maxLength = 2000;
      notes.value = item.notes || '';
      const save = document.createElement('button');
      save.type = 'button';
      save.className = 'btn-outline';
      save.textContent = 'Salvar';
      save.addEventListener('click', async () => {
        if (save.disabled) return;
        save.disabled = true;
        try {
          await api(`/applications/${item.id}`, { method: 'PUT', body: JSON.stringify({ status: select.value, notes: notes.value }) });
          setStatus('Acompanhamento atualizado.');
        } catch (e) {
          setStatus(e.message);
        } finally {
          save.disabled = false;
        }
      });
      tools.append(select, notes, save);
      card.append(title, link, tools);
      root.append(card);
    }
    setStatus(`${apps.length} candidaturas no seu acompanhamento.`);
  } catch (e) {
    setStatus(e.message);
  }
}

document.querySelectorAll('[data-tab]').forEach(button => button.addEventListener('click', () => {
  document.querySelectorAll('[data-tab]').forEach(x => x.classList.toggle('active', x === button));
  const matches = button.dataset.tab === 'matches';
  byId('matches-panel').hidden = !matches;
  byId('applications-panel').hidden = matches;
  if (!matches) loadApplications();
}));
