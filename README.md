# SIGO - Sistema de Gestão Operacional / Operational Management System

[Português](#português) | [English](#english)

---

## Português

O SIGO é um Sistema de Gestão Operacional robusto desenvolvido em .NET e WPF, projetado para otimizar fluxos de trabalho industriais e geração de relatórios de dados.

### 🚀 Visão Geral

Este repositório apresenta a arquitetura e implementação do SIGO, destacando práticas modernas de desenvolvimento de software, incluindo:
- **Arquitetura**: Padrão MVVM (Model-View-ViewModel).
- **Frontend**: WPF (Windows Presentation Foundation) com interfaces ricas em XAML.
- **Web Embarcada**: Integração com WebView2 para renderização dinâmica de relatórios.
- **Armazenamento de Dados**: SQLite para persistência local.
- **Segurança**: Camada modular de autenticação e autorização.

### 🏗️ Stack Técnica

- **Framework**: .NET 8.0
- **UI**: WPF (C# / XAML)
- **Banco de Dados**: SQLite (EF Core / Dapper)
- **Relatórios**: WebView2 (HTML/CSS/JS)
- **Visualização**: OxyPlot

### 📁 Estrutura do Repositório

- `SIGO`: Ponto de entrada principal da aplicação e recursos de UI.
- `SIGO.UI`: Componentes de UI principais, views e ativos web.
- `SIGO.Core`: Modelos de domínio, interfaces e abstrações de lógica de negócio.
- `SIGO.Data`: Camada de acesso a dados e gestão de banco de dados.
- `SIGO.Auth`: Serviços de identidade e segurança.

### 🔒 Nota de Sanitização

Esta é uma versão pública do projeto. Para proteger informações proprietárias e fluxos de negócio:
- Nomes de empresas e identificadores específicos foram substituídos por placeholders.
- Ativos proprietários (logos, ícones) foram removidos.
- Formulários HTML específicos de negócio foram substituídos por placeholders.

### 🔐 Configuração de Segurança (Obrigatória)

Antes de executar o SIGO pela primeira vez, defina a variável de ambiente abaixo com uma senha forte para bootstrap do usuário admin:

- `SIGO_BOOTSTRAP_ADMIN_PASSWORD`

Regras mínimas:
- 12+ caracteres
- Pelo menos 1 letra maiúscula, 1 minúscula, 1 número e 1 símbolo

Exemplo no PowerShell:

```powershell
$env:SIGO_BOOTSTRAP_ADMIN_PASSWORD = "Sigo#Admin2026!"
dotnet run --project SIGO/SIGO.csproj
```

Observação: o projeto não usa mais credencial padrão fixa para ambiente público.

---

## English

SIGO is a robust Operational Management System built with .NET and WPF, designed to streamline industrial workflows and data reporting.

### 🚀 Overview

This repository showcases the architecture and implementation of SIGO, highlighting modern software development practices including:
- **Architecture**: MVVM (Model-View-ViewModel) pattern.
- **Frontend**: WPF (Windows Presentation Foundation) with rich XAML interfaces.
- **Embedded Web**: WebView2 integration for dynamic report rendering.
- **Data Store**: SQLite for local persistence.
- **Security**: Modular authentication and authorization layer.

### 🏗️ Technical Stack

- **Framework**: .NET 8.0
- **UI**: WPF (C# / XAML)
- **Database**: SQLite (EF Core / Dapper)
- **Reporting**: WebView2 (HTML/CSS/JS)
- **Visualization**: OxyPlot

### 📁 Repository Structure

- `SIGO`: Main application entry point and UI resources.
- `SIGO.UI`: Core UI components, views, and web assets.
- `SIGO.Core`: Domain models, interfaces, and business logic abstractions.
- `SIGO.Data`: Data access layer and database management.
- `SIGO.Auth`: Identity and security services.

### 🔒 Sanitization Note

This is a public version of the project. To protect proprietary information and business workflows:
- Company names and specific identifiers have been replaced with placeholders.
- Proprietary assets (logos, icons) have been removed.
- Business-specific HTML forms have been replaced with placeholders.

### 🔐 Security Setup (Required)

Before the first run, configure the environment variable below with a strong bootstrap password for the admin account:

- `SIGO_BOOTSTRAP_ADMIN_PASSWORD`

Minimum rules:
- 12+ characters
- At least 1 uppercase letter, 1 lowercase letter, 1 number, and 1 symbol

PowerShell example:

```powershell
$env:SIGO_BOOTSTRAP_ADMIN_PASSWORD = "Sigo#Admin2026!"
dotnet run --project SIGO/SIGO.csproj
```

Note: the public project no longer uses a fixed default credential.

## 📄 License

This project is licensed under the SIGO Non-Commercial Source-Available License v1.0.

- Commercial use is not allowed without prior written permission.
- Commercial rights are exclusively reserved to the author.
- You may study the code and apply its philosophy in independent projects.

See the [LICENSE](LICENSE) file for full terms.
