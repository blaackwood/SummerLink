<p align="center">
  <img src="assets/banner.svg" alt="SummerLink - multiplayer da comunidade para My Summer Car" width="100%">
</p>

<p align="center">
  <a href="README.md">English</a> · <b>Português (BR)</b>
</p>

<p align="center">
  <img alt="Status: beta" src="https://img.shields.io/badge/STATUS-BETA-F28C28?style=for-the-badge&labelColor=14110E">
  <img alt="Plataforma: Windows" src="https://img.shields.io/badge/PLATAFORMA-WINDOWS-F2EBDD?style=for-the-badge&labelColor=14110E">
  <img alt=".NET Framework" src="https://img.shields.io/badge/.NET-FRAMEWORK-B5532A?style=for-the-badge&labelColor=14110E">
  <img alt="Linguagem: C#" src="https://img.shields.io/badge/LINGUAGEM-C%23-8E3B22?style=for-the-badge&labelColor=14110E">
</p>

<p align="center">
  Uma integração multiplayer da comunidade para <i>My Summer Car</i>.
</p>

<p align="center">
  <a href="#-visão-geral">Visão geral</a> ·
  <a href="#-componentes">Componentes</a> ·
  <a href="#-compilando-a-partir-do-código-fonte">Compilação</a> ·
  <a href="#-releases-e-atualizações-automáticas">Atualizações</a> ·
  <a href="#-documentação">Docs</a> ·
  <a href="#-componentes-de-terceiros">Terceiros</a> ·
  <a href="#-licença">Licença</a>
</p>

---

> [!WARNING]
> **Beta / experimental.** O SummerLink está em desenvolvimento ativo. O comportamento do multiplayer, a sincronização e o desempenho ainda estão em teste, então não presuma que todos os recursos são estáveis.

**Requisitos:** Windows e uma cópia original de *My Summer Car* (Steam). O MSCLoader é instalado pelo instalador completo. O SummerLink é um mod gratuito e não inclui o jogo.

## 🚗 Visão geral

O **SummerLink** é um projeto multiplayer em desenvolvimento para *My Summer Car*.

Este repositório contém o código-fonte em C# do plugin dentro do jogo, do launcher, do protocolo de rede compartilhado, do instalador e dos testes de fumaça (smoke tests).

## 🔧 Componentes

| Pasta | O que é |
| :-- | :-- |
| [`Plugin/`](Plugin) | Integração dentro do jogo e pontes de sincronização |
| [`Launcher/`](Launcher) | Código-fonte do launcher para Windows |
| [`Shared/Protocol/`](Shared/Protocol) | Codecs compartilhados de mensagens e estado de rede |
| [`Installer/`](Installer) | Código-fonte do instalador para Windows |
| [`Tests/`](Tests) | Testes de fumaça do protocolo e da ponte do launcher |
| [`Build/`](Build) | Scripts .bat de compilação e testes para Windows |
| [`Docs/`](Docs) | Notas selecionadas de arquitetura e protocolo |

## 🛠 Compilando a partir do código-fonte

O SummerLink é voltado para Windows / .NET Framework e usa as assemblies que acompanham uma instalação legítima do *My Summer Car* e do MSCLoader. Os binários do jogo e do loader **não** estão incluídos neste repositório de propósito.

Em uma máquina de desenvolvimento Windows, com o jogo e o MSCLoader instalados nos caminhos esperados:

```bat
:: 1. Compila o protocolo compartilhado e roda os testes de fumaça
Build\BuildAndTest.bat

:: 2. Compila o plugin
Build\BuildPlugin.bat

:: 3. Compila o launcher
Build\BuildLauncher.bat
```

> [!NOTE]
> Os scripts de compilação esperam, por enquanto, o jogo na pasta padrão da biblioteca do Steam e o MSCLoader 1.4.2 em `Dependencies\MSCLoader-1.4.2-Extracted\Managed`. Ajuste esses caminhos locais se a sua instalação for diferente.

## 📦 Releases e atualizações automáticas

As GitHub Releases são usadas para as versões públicas. O launcher verifica a última release e oferece uma atualização quando há uma versão mais nova.

- **Pacotes pequenos e focados.** O ZIP de atualização contém apenas `MscCoop.dll`, `MscCoop.Protocol.dll` e o launcher, mais um manifesto SHA-256. Arquivos do WreckMP, do MSCLoader, do Steam e do jogo nunca são incluídos.
- **Aplicação segura.** Um helper separado, com privilégios elevados, verifica o manifesto, espera o launcher fechar, se recusa a atualizar enquanto o *My Summer Car* estiver aberto e faz backup dos três arquivos de destino, para permitir rollback, antes de aplicar a atualização.
- **Instalador incluso.** Novas instalações recebem o helper pelo instalador.
- **Notas de versão no launcher.** O launcher lê as notas da última release no GitHub. As notas podem ter seções `[EN]` e `[PT-BR]`, e o launcher lembra o idioma escolhido (inglês por padrão, português do Brasil opcional).

> [!NOTE]
> A primeira atualização pública foi publicada como release beta. Considere o recurso em beta até que ele tenha sido testado em vários PCs.

## 📚 Documentação

Mais detalhes estão em [`Docs/`](Docs) (em inglês):

- [Atualizações automáticas](Docs/Automatic-updates.md)
- [Protocolo v1](Docs/Protocol-v1.md) · [Protocolo v2](Docs/Protocol-v2.md)
- [Arquitetura de sincronização do mundo](Docs/World-Sync-Architecture.md)
- [Mapa de componentes do jogo](Docs/Game-Component-Map.md)
- [Integração com o Steam](Docs/Steam-integration.md)
- [UX do launcher (0.2.19)](Docs/Launcher-UX-0.2.19.md)
- Notas de versão: [v0.2.19](Docs/Release-notes-v0.2.19.md) · [v0.2.20](Docs/Release-notes-v0.2.20.md) · [v0.2.21](Docs/Release-notes-v0.2.21.md)

## 🤝 Componentes de terceiros

O SummerLink é um projeto com identidade própria, mas a sua camada de compatibilidade atual ainda interopera com o runtime de terceiros **WreckMP** e usa nomes de tipos e identificadores de API expostos por esse componente. Esses identificadores são mantidos onde necessário para a compatibilidade.

WreckMP, MSCLoader, Unity, PlayMaker, Steamworks e *My Summer Car* continuam sendo produtos de terceiros. Os nomes, binários, marcas e licenças pertencem aos respectivos donos.

Nenhum binário de jogo ou de runtime de terceiros é incluído neste repositório, e ele não reivindica a propriedade deles. Obtenha e use esses componentes apenas pelos canais legítimos de distribuição e de acordo com as respectivas licenças. Veja [`THIRD-PARTY-NOTICES.md`](THIRD-PARTY-NOTICES.md).

## 📄 Licença

Nenhuma licença de código aberto foi concedida até o momento. A menos que um arquivo de licença seja adicionado, o código-fonte é visível publicamente, mas reutilização, redistribuição e modificação não são permitidas automaticamente. Os componentes de terceiros continuam sujeitos às suas próprias licenças.

---

<p align="center">
  <img src="assets/icon.svg" alt="Ícone do SummerLink" width="64"><br>
  <sub>O SummerLink é um projeto não oficial da comunidade e não tem ligação com os desenvolvedores de <i>My Summer Car</i>.</sub>
</p>
