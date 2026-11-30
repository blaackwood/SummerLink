const API = 'https://api.github.com/repos/blaackwood/SummerLink/releases';
const $ = id => document.getElementById(id);

const translations = {
  en: {
    pageTitle: 'SummerLink — My Summer Car Multiplayer',
    description: 'SummerLink — free community multiplayer mod for My Summer Car (requires the game on Steam)',
    navFeatures: 'FEATURES', navDownloads: 'DOWNLOADS', navNews: 'NEWS', navGuide: 'GETTING STARTED',
    heroEyebrow: '✳ COMMUNITY MULTIPLAYER PROJECT',
    heroTitle: 'Your garage.<br><em>Your friends.</em><br>One summer.',
    heroText: 'Bring your friends into the world of My Summer Car. Build, drive, explore and cause trouble together.',
    heroDownload: 'DOWNLOAD SUMMERLINK ↓', heroSource: 'VIEW SOURCE ↗', freeText: 'FREE MOD • REQUIRES MY SUMMER CAR • BETA',
    reqLabel: 'Requirements:', reqText: 'Windows • a legitimate copy of My Summer Car (Steam). MSCLoader is installed for you.',
    reqNote: 'SummerLink is a free mod. It does not include the game.',
    ticker: 'SUMMERLINK ✳ MY SUMMER CAR ✳ BUILD • DRIVE • EXPLORE ✳ FREE COMMUNITY MOD',
    featuresEyebrow: '01 / THE EXPERIENCE', featuresTitle: 'More than a drive.',
    featureBuildTitle: 'BUILD TOGETHER', featureBuildText: 'Work on the Satsuma and share the chaos of the garage.',
    featureExploreTitle: 'EXPLORE TOGETHER', featureExploreText: 'Take the roads, visit places and experience the summer as a crew.',
    featureSetupTitle: 'SIMPLE SETUP', featureSetupText: 'Install, update and manage supported mods with the SummerLink launcher.',
    downloadsEyebrow: '02 / GET ON THE ROAD', downloadsTitle: 'Ready to join?',
    recommended: 'RECOMMENDED', setupTitle: 'FULL INSTALLER', setupText: 'Everything you need for a fresh SummerLink installation.',
    setupButton: 'DOWNLOAD INSTALLER', setupNote: 'For new players • Windows',
    existingUsers: 'EXISTING USERS', updateTitle: 'UPDATE PACKAGE',
    updateText: 'For existing installations. The launcher can also check for updates automatically.',
    updateButton: 'DOWNLOAD UPDATE', updateNote: 'For current players',
    latestVersion: 'Latest version:', versionLoading: 'Loading…', releaseUnavailable: 'Unavailable', allReleases: 'All releases ↗', downloadDetails: 'DOWNLOAD DETAILS & SHA-256 ↗',
    newsEyebrow: '03 / WHAT’S NEW', newsTitle: 'Fresh from the garage.',
    newsLoading: 'Loading latest releases…', newsError: 'Could not load updates. Visit GitHub releases for details.',
    releaseDetails: 'View release details ↗', releaseSummary: 'SummerLink update. Open the release page to see the complete list of changes.',
    guideEyebrow: '04 / FIRST TIME HERE?', guideTitle: 'Three steps. Then go.',
    stepInstallTitle: 'INSTALL', stepInstallText: 'Download and run the full setup. Select your My Summer Car folder.',
    stepLaunchTitle: 'LAUNCH', stepLaunchText: 'Open SummerLink and follow the instructions to create or join a room.',
    stepPlayTitle: 'PLAY', stepPlayText: 'Invite your friends and enjoy the ride. This is a beta project.',
    betaHeading: 'BETA PROJECT — ', betaText: 'SummerLink is free and independently developed. Multiplayer synchronization, compatibility and performance are still being tested. My Summer Car is a trademark of its respective owner. This is an unofficial community project.',
    footerText: 'Made by the community, for the community. Free community mod. Requires My Summer Car.',
    footerSource: 'SOURCE', footerLicense: 'LICENSE', footerSupport: 'SUPPORT',
    footerCopyright: '© 2026 SUMMERLINK COMMUNITY PROJECT',
    languageButton: 'PT-BR', languageLabel: 'Switch language to Portuguese',
    releaseOriginalNote: 'Full release notes are available on GitHub.'
  },
  pt: {
    pageTitle: 'SummerLink — Multijogador de My Summer Car',
    description: 'SummerLink — mod comunitário e gratuito de multijogador para My Summer Car (exige o jogo na Steam)',
    navFeatures: 'RECURSOS', navDownloads: 'DOWNLOADS', navNews: 'NOVIDADES', navGuide: 'COMO COMEÇAR',
    heroEyebrow: '✳ PROJETO COMUNITÁRIO MULTIJOGADOR',
    heroTitle: 'Sua garagem.<br><em>Seus amigos.</em><br>Um verão.',
    heroText: 'Traga seus amigos para o mundo de My Summer Car. Construam, dirijam, explorem e aprontem juntos.',
    heroDownload: 'BAIXAR SUMMERLINK ↓', heroSource: 'VER CÓDIGO ↗', freeText: 'MOD GRATUITO • EXIGE MY SUMMER CAR • BETA',
    reqLabel: 'Requisitos:', reqText: 'Windows • uma cópia original de My Summer Car (Steam). O MSCLoader é instalado para você.',
    reqNote: 'O SummerLink é um mod gratuito. O jogo não está incluso.',
    ticker: 'SUMMERLINK ✳ MY SUMMER CAR ✳ CONSTRUA • DIRIJA • EXPLORE ✳ MOD COMUNITÁRIO GRATUITO',
    featuresEyebrow: '01 / A EXPERIÊNCIA', featuresTitle: 'Muito mais que dirigir.',
    featureBuildTitle: 'CONSTRUAM JUNTOS', featureBuildText: 'Trabalhem no Satsuma e compartilhem a bagunça da garagem.',
    featureExploreTitle: 'EXPLOREM JUNTOS', featureExploreText: 'Peguem a estrada, visitem lugares e aproveitem o verão em equipe.',
    featureSetupTitle: 'INSTALAÇÃO SIMPLES', featureSetupText: 'Instale, atualize e gerencie os mods compatíveis pelo launcher do SummerLink.',
    downloadsEyebrow: '02 / PÉ NA ESTRADA', downloadsTitle: 'Pronto para jogar?',
    recommended: 'RECOMENDADO', setupTitle: 'INSTALADOR COMPLETO', setupText: 'Tudo o que você precisa para instalar o SummerLink do zero.',
    setupButton: 'BAIXAR INSTALADOR', setupNote: 'Para novos jogadores • Windows',
    existingUsers: 'QUEM JÁ USA', updateTitle: 'PACOTE DE ATUALIZAÇÃO',
    updateText: 'Para instalações existentes. O launcher também pode procurar atualizações automaticamente.',
    updateButton: 'BAIXAR ATUALIZAÇÃO', updateNote: 'Para quem já joga',
    latestVersion: 'Versão mais recente:', versionLoading: 'Carregando…', releaseUnavailable: 'Indisponível', allReleases: 'Todas as versões ↗', downloadDetails: 'DETALHES DOS DOWNLOADS E SHA-256 ↗',
    newsEyebrow: '03 / NOVIDADES', newsTitle: 'Direto da garagem.',
    newsLoading: 'Carregando as atualizações…', newsError: 'Não foi possível carregar as novidades. Acesse as versões no GitHub para conferir os detalhes.',
    releaseDetails: 'Ver detalhes da versão ↗', releaseSummary: 'Atualização do SummerLink. Acesse a página da versão para conferir a lista completa de alterações.',
    guideEyebrow: '04 / PRIMEIRA VEZ AQUI?', guideTitle: 'Três passos. E pronto.',
    stepInstallTitle: 'INSTALAR', stepInstallText: 'Baixe e execute o instalador completo. Selecione a pasta do My Summer Car.',
    stepLaunchTitle: 'ABRIR', stepLaunchText: 'Abra o SummerLink e siga as instruções para criar ou entrar em uma sala.',
    stepPlayTitle: 'JOGAR', stepPlayText: 'Convide seus amigos e aproveitem a experiência. O projeto ainda está em fase beta.',
    betaHeading: 'PROJETO BETA — ', betaText: 'O SummerLink é gratuito e desenvolvido de forma independente. A sincronização do modo multijogador, a compatibilidade e o desempenho ainda estão em fase de testes. My Summer Car é uma marca registrada de seu respectivo proprietário. Este é um projeto comunitário não oficial.',
    footerText: 'Feito pela comunidade, para a comunidade. Mod gratuito. Exige o My Summer Car.',
    footerSource: 'CÓDIGO-FONTE', footerLicense: 'LICENÇA', footerSupport: 'SUPORTE',
    footerCopyright: '© 2026 PROJETO COMUNITÁRIO SUMMERLINK',
    languageButton: 'EN', languageLabel: 'Mudar idioma para inglês',
    releaseOriginalNote: 'As notas completas da versão estão disponíveis no GitHub.'
  }
};

function getInitialLanguage() {
  try {
    const saved = localStorage.getItem('summerlink-language');
    if (saved === 'en' || saved === 'pt') return saved;
  } catch (_) {}
  return (navigator.language || '').toLowerCase().startsWith('pt') ? 'pt' : 'en';
}

let lang = getInitialLanguage();
let releases = [];

function renderNews() {
  const box = $('newslist');
  const t = translations[lang];

  if (box.dataset.state === 'loading') {
    box.textContent = t.newsLoading;
    return;
  }
  if (box.dataset.state === 'error') {
    box.textContent = t.newsError;
    return;
  }
  if (!releases.length) {
    box.textContent = t.newsError;
    return;
  }

  box.innerHTML = releases.map(release => {
    const date = new Date(release.published_at || release.created_at);
    const dateText = new Intl.DateTimeFormat(lang === 'pt' ? 'pt-BR' : 'en-US').format(date);
    const name = escapeHtml(release.name || release.tag_name);
    const summary = lang === 'pt'
      ? t.releaseSummary + ' ' + t.releaseOriginalNote
      : escapeHtml((release.body || t.releaseSummary).replace(/[#>*_`]/g, '').slice(0, 700));
    return '<article><time>' + dateText + '</time><div><b>' + name + '</b><p>' + summary +
      '</p><a href="' + escapeHtml(release.html_url) + '" target="_blank" rel="noopener noreferrer">' +
      t.releaseDetails + '</a></div></article>';
  }).join('');
}

function escapeHtml(value) {
  return String(value).replace(/[&<>"']/g, character => ({
    '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;'
  })[character]);
}

function setLanguage(nextLanguage) {
  lang = nextLanguage;
  const t = translations[lang];

  document.documentElement.lang = lang === 'pt' ? 'pt-BR' : 'en';
  document.title = t.pageTitle;
  $('page-description').content = t.description;

  document.querySelectorAll('[data-i18n]').forEach(element => {
    const key = element.dataset.i18n;
    if (Object.prototype.hasOwnProperty.call(t, key)) element.textContent = t[key];
  });

  document.querySelectorAll('[data-i18n-html]').forEach(element => {
    const key = element.dataset.i18nHtml;
    if (Object.prototype.hasOwnProperty.call(t, key)) element.innerHTML = t[key];
  });

  $('lang').textContent = t.languageButton;
  $('lang').setAttribute('aria-label', t.languageLabel);
  renderNews();

  try {
    localStorage.setItem('summerlink-language', lang);
  } catch (_) {}
}

$('lang').addEventListener('click', () => {
  setLanguage(lang === 'en' ? 'pt' : 'en');
});

async function loadCurrentRelease() {
  try {
    const response = await fetch('release.json?v=' + Date.now(), { cache: 'no-store' });
    if (!response.ok) throw new Error('Latest release manifest is not available');

    const release = await response.json();
    if (!release.tag_name || !release.installer || !release.update)
      throw new Error('Latest release manifest is incomplete');

    $('version').textContent = release.tag_name;
    $('setup').href = release.installer.browser_download_url;
    $('setup').classList.remove('download-unavailable');
    $('setup').removeAttribute('aria-disabled');
    $('setup').removeAttribute('tabindex');

    $('update').href = release.update.browser_download_url;
    $('update').classList.remove('download-unavailable');
    $('update').removeAttribute('aria-disabled');
    $('update').removeAttribute('tabindex');
  } catch (error) {
    $('version').textContent = translations[lang].releaseUnavailable;
    for (const id of ['setup', 'update']) {
      $(id).removeAttribute('href');
      $(id).classList.add('download-unavailable');
      $(id).setAttribute('aria-disabled', 'true');
      $(id).setAttribute('tabindex', '-1');
    }
    console.error('[SummerLink] Could not load current release:', error);
  }
}

async function loadReleases() {
  const box = $('newslist');
  box.dataset.state = 'loading';
  renderNews();

  try {
    const response = await fetch(API);
    if (!response.ok) throw new Error('GitHub releases request failed');

    const data = await response.json();
    releases = data.filter(item => !item.draft).slice(0, 5);

    box.dataset.state = 'ready';
    renderNews();
  } catch (_) {
    box.dataset.state = 'error';
    renderNews();
  }
}

setLanguage(lang);
loadCurrentRelease();
loadReleases();
