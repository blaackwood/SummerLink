const RELEASE_MANIFEST = 'release.json';
const $ = id => document.getElementById(id);

const text = {
  en: {
    pageTitle:'Download SummerLink — Official Downloads', description:'Official SummerLink downloads, release information and SHA-256 file checksums.',
    navFeatures:'FEATURES',navDownloads:'DOWNLOADS',navNews:'NEWS',navGuide:'GETTING STARTED',
    eyebrow:'OFFICIAL SUMMERLINK DOWNLOADS',title:'Get on the road.<br><em>Bring your friends.</em>',
    intro:'Choose the package that matches your installation. Downloads are served directly from the official SummerLink GitHub release.',
    latestRelease:'LATEST RELEASE',newInstall:'NEW INSTALLATION',recommended:'RECOMMENDED',
    installerTitle:'Full installer',installerDescription:'For players installing SummerLink for the first time. Includes the components needed for setup.',
    fileSize:'File size',downloadInstaller:'DOWNLOAD INSTALLER ↓',copyHash:'COPY HASH',
    existingInstall:'EXISTING INSTALLATION',manualOption:'MANUAL OPTION',updateTitle:'Update package',
    updateDescription:'For players who already have SummerLink installed. The launcher can also check for updates automatically.',
    downloadUpdate:'DOWNLOAD UPDATE ↓',verifyEyebrow:'FILE INTEGRITY',verifyTitle:'Check your download.',
    verifyText:'A SHA-256 checksum is a unique fingerprint of a file. After downloading, calculate the checksum on your PC and compare it with the value shown above. Matching values mean the file is identical to the official release.',
    windowsCommand:'WINDOWS POWERSHELL COMMAND',copyCommand:'COPY COMMAND',
    securityNote:'This beta installer is not digitally signed, so Windows may identify its publisher as unknown. A matching SHA-256 confirms file integrity only; it does not prove that a file is malware-free or replace antivirus scanning. Only download SummerLink from this official website or the official GitHub repository.',
    stepsEyebrow:'FIRST TIME INSTALLING?',stepsTitle:'Three steps to get started.',
    stepOneTitle:'DOWNLOAD',stepOneText:'Choose the full installer above and save it to your PC.',
    stepTwoTitle:'INSTALL',stepTwoText:'Run the setup and select your My Summer Car installation folder.',
    stepThreeTitle:'PLAY',stepThreeText:'Open SummerLink, create a room or join your friends.',
    needOlder:'Looking for an older version or full release notes?',allReleases:'VIEW ALL RELEASES ↗',
    footerText:'Made by the community, for the community. Free community mod. Requires My Summer Car.',footerHome:'HOME',
    footerSource:'SOURCE',footerSupport:'SUPPORT',footerCopyright:'© 2026 SUMMERLINK COMMUNITY PROJECT',
    languageButton:'PT-BR',languageLabel:'Switch language to Portuguese',
    copied:'COPIED',copyFailed:'COPY FAILED',unavailable:'Not published in this release',
    hashUnavailable:'SHA-256 not available for this file',loadingAsset:'Loading release asset…',
    loadingHash:'Loading SHA-256…',releaseUnavailable:'Release information unavailable'
  },
  pt: {
    pageTitle:'Baixar SummerLink — Downloads oficiais',description:'Downloads oficiais do SummerLink, informações das versões e hashes SHA-256 dos arquivos.',
    navFeatures:'RECURSOS',navDownloads:'DOWNLOADS',navNews:'NOVIDADES',navGuide:'COMO COMEÇAR',
    eyebrow:'DOWNLOADS OFICIAIS DO SUMMERLINK',title:'Pegue a estrada.<br><em>Chame seus amigos.</em>',
    intro:'Escolha o pacote adequado à sua instalação. Os downloads são servidos diretamente pela versão oficial do SummerLink no GitHub.',
    latestRelease:'VERSÃO MAIS RECENTE',newInstall:'NOVA INSTALAÇÃO',recommended:'RECOMENDADO',
    installerTitle:'Instalador completo',installerDescription:'Para quem vai instalar o SummerLink pela primeira vez. Inclui os componentes necessários para a instalação.',
    fileSize:'Tamanho do arquivo',downloadInstaller:'BAIXAR INSTALADOR ↓',copyHash:'COPIAR HASH',
    existingInstall:'INSTALAÇÃO EXISTENTE',manualOption:'OPÇÃO MANUAL',updateTitle:'Pacote de atualização',
    updateDescription:'Para quem já tem o SummerLink instalado. O launcher também pode procurar atualizações automaticamente.',
    downloadUpdate:'BAIXAR ATUALIZAÇÃO ↓',verifyEyebrow:'INTEGRIDADE DO ARQUIVO',verifyTitle:'Confira seu download.',
    verifyText:'O SHA-256 é uma impressão digital única do arquivo. Depois de baixar, calcule o hash no seu PC e compare com o valor exibido acima. Valores iguais indicam que o arquivo é idêntico ao publicado na versão oficial.',
    windowsCommand:'COMANDO DO POWERSHELL NO WINDOWS',copyCommand:'COPIAR COMANDO',
    securityNote:'Este instalador beta não possui assinatura digital, então o Windows pode identificar o editor como desconhecido. Um SHA-256 correspondente confirma somente a integridade do arquivo; não prova que ele está livre de vírus nem substitui a verificação por antivírus. Baixe o SummerLink apenas deste site ou do repositório oficial no GitHub.',
    stepsEyebrow:'INSTALANDO PELA PRIMEIRA VEZ?',stepsTitle:'Três passos para começar.',
    stepOneTitle:'BAIXAR',stepOneText:'Escolha o instalador completo acima e salve no seu computador.',
    stepTwoTitle:'INSTALAR',stepTwoText:'Execute o instalador e selecione a pasta onde o My Summer Car está instalado.',
    stepThreeTitle:'JOGAR',stepThreeText:'Abra o SummerLink, crie uma sala ou entre na sala dos seus amigos.',
    needOlder:'Procurando uma versão antiga ou as notas completas de atualização?',allReleases:'VER TODAS AS VERSÕES ↗',
    footerText:'Feito pela comunidade, para a comunidade. Mod gratuito. Exige o My Summer Car.',footerHome:'INÍCIO',
    footerSource:'CÓDIGO-FONTE',footerSupport:'SUPORTE',footerCopyright:'© 2026 PROJETO COMUNITÁRIO SUMMERLINK',
    languageButton:'EN',languageLabel:'Mudar idioma para inglês',
    copied:'COPIADO',copyFailed:'FALHA AO COPIAR',unavailable:'Não publicado nesta versão',
    hashUnavailable:'SHA-256 não disponível para este arquivo',loadingAsset:'Carregando arquivo da versão…',
    loadingHash:'Carregando SHA-256…',releaseUnavailable:'Informações da versão indisponíveis'
  }
};

function initialLanguage(){
  try{
    const saved=localStorage.getItem('summerlink-language');
    if(saved==='en'||saved==='pt') return saved;
  }catch(_){}
  return (navigator.language||'').toLowerCase().startsWith('pt')?'pt':'en';
}

let lang=initialLanguage();
let currentReleaseDate=null;
let currentAssets=null;
let releaseLoadFailed=false;

function formatBytes(bytes){
  if(!Number.isFinite(bytes)||bytes<0) return '—';
  if(bytes<1024) return bytes+' B';
  if(bytes<1024*1024) return (bytes/1024).toFixed(1)+' KB';
  return (bytes/(1024*1024)).toFixed(1)+' MB';
}

function setFile(kind,asset){
  const t=text[lang];
  const name=$(kind+'-name');
  const size=$(kind+'-size');
  const hash=$(kind+'-hash');
  const link=$(kind+'-download');
  const copyButton=document.querySelector('[data-copy="'+kind+'-hash"]');

  if(!asset){
    name.textContent=t.unavailable;
    size.textContent='—';
    hash.textContent=t.hashUnavailable;
    link.removeAttribute('href');
    link.classList.add('download-unavailable');
    link.setAttribute('aria-disabled','true');
    link.setAttribute('tabindex','-1');
    if(copyButton) copyButton.disabled=true;
    return;
  }

  name.textContent=asset.name;
  size.textContent=formatBytes(asset.size);
  link.href=asset.browser_download_url;
  link.classList.remove('download-unavailable');
  link.removeAttribute('aria-disabled');
  link.removeAttribute('tabindex');

  const digest=(asset.digest||'').replace(/^sha256:/i,'').toLowerCase();
  const valid=/^[a-f0-9]{64}$/.test(digest);
  hash.textContent=valid?digest:t.hashUnavailable;
  if(copyButton) copyButton.disabled=!valid;
}

function updateCommand(){
  const installerName=currentAssets&&currentAssets.installer
    ? currentAssets.installer.name
    : text[lang].unavailable;
  $('verify-command').textContent='Get-FileHash ".\\'+installerName+'" -Algorithm SHA256';
}

function setLanguage(next){
  lang=next;
  const t=text[lang];
  document.documentElement.lang=lang==='pt'?'pt-BR':'en';
  document.title=t.pageTitle;
  $('page-description').content=t.description;

  document.querySelectorAll('[data-i18n]').forEach(el=>{
    const key=el.dataset.i18n;
    if(Object.prototype.hasOwnProperty.call(t,key)) el.textContent=t[key];
  });
  document.querySelectorAll('[data-i18n-html]').forEach(el=>{
    const key=el.dataset.i18nHtml;
    if(Object.prototype.hasOwnProperty.call(t,key)) el.innerHTML=t[key];
  });

  $('lang').textContent=t.languageButton;
  $('lang').setAttribute('aria-label',t.languageLabel);

  if(releaseLoadFailed){
    $('release-version').textContent=t.releaseUnavailable;
  }
  if(currentReleaseDate){
    $('release-date').textContent=new Intl.DateTimeFormat(
      lang==='pt'?'pt-BR':'en-US',{dateStyle:'medium'}
    ).format(currentReleaseDate);
  }
  if(currentAssets){
    setFile('installer',currentAssets.installer);
    setFile('update',currentAssets.update);
    updateCommand();
  }

  document.querySelectorAll('.copy-hash.copy-success').forEach(button=>{
    button.textContent=t.copied;
  });
  try{localStorage.setItem('summerlink-language',lang);}catch(_){}
}

$('lang').addEventListener('click',()=>{
  setLanguage(lang==='en'?'pt':'en');
});

async function loadRelease(){
  try{
    const response=await fetch(RELEASE_MANIFEST+'?v='+Date.now(),{cache:'no-store'});
    if(!response.ok) throw new Error('Latest release manifest is not available');

    const release=await response.json();
    if(!release.tag_name||!release.installer||!release.update){
      throw new Error('Latest release manifest is incomplete');
    }

    currentReleaseDate=new Date(release.published_at);
    if(!Number.isNaN(currentReleaseDate.getTime())){
      $('release-date').textContent=new Intl.DateTimeFormat(
        lang==='pt'?'pt-BR':'en-US',{dateStyle:'medium'}
      ).format(currentReleaseDate);
    }else{
      $('release-date').textContent='';
    }

    $('release-version').textContent=release.tag_name;
    currentAssets={
      installer:release.installer,
      update:release.update
    };
    releaseLoadFailed=false;
    setFile('installer',currentAssets.installer);
    setFile('update',currentAssets.update);
    updateCommand();
  }catch(error){
    releaseLoadFailed=true;
    currentAssets={installer:null,update:null};
    $('release-version').textContent=text[lang].releaseUnavailable;
    $('release-date').textContent='';
    setFile('installer',null);
    setFile('update',null);
    updateCommand();
    console.error('[SummerLink] Could not load release metadata:',error);
  }
}

document.querySelectorAll('.copy-hash').forEach(button=>{
  button.addEventListener('click',async()=>{
    const target=$(button.dataset.copy);
    if(!target||button.disabled) return;
    try{
      await navigator.clipboard.writeText(target.textContent.trim());
      button.textContent=text[lang].copied;
      button.classList.add('copy-success');
    }catch(_){
      button.textContent=text[lang].copyFailed;
    }
  });
});

setLanguage(lang);
loadRelease();
