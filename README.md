# MARTIN GESCOM

MARTIN GESCOM est une application Windows locale de gestion commerciale, pensée pour une utilisation au clavier et distribuée sous forme d'un exécutable autonome. Elle gère les clients, les articles, les factures, les bons de livraison, les devis, les avoirs, les ventes comptant, les PDF et la liaison comptable Oxygène.

## Fonctionnalités

La version 2.0.1 contient un bouton temporaire `[TEST] HELLO WORLD` sur l'écran d'accueil pour vérifier
le mécanisme de mise à jour automatique.

### Fichiers clients et articles

- Création, modification, suppression et recherche des clients.
- Code client obligatoire, avec nom, adresse, SIRET, numéro de TVA et coordonnées facultatifs.
- Catégories client `Artisan` et `Particulier`, avec sélection du tarif 1 ou 2.
- Catalogue d'articles avec recherche distincte par code et par libellé.
- Six tarifs par article, import CSV et mise à jour des articles existants.
- Notes internes article non affichées sur les documents.
- Désignations libres acceptées sans créer automatiquement d'article.

### Saisie commerciale

- Factures indépendantes, factures issues de BL, bons de livraison, devis et avoirs.
- Saisie séparée code / libellé, choix du tarif et calcul automatique HT / TTC.
- Quantités décimales ou négatives et taux de TVA configurables.
- Avertissement unique par tentative lorsqu'une quantité est oubliée.
- Les lignes commençant par une date complète peuvent être saisies sans quantité, prix ni TVA.
- Vente comptant sans nom ni adresse obligatoires.
- Regroupement des BL dans la facture brouillon du client.
- Conservation du numéro imprimé sur le BL dans la facture associée.
- Possibilité de reclasser une facture entre « brouillon » et « issue des BL ».
- Validation définitive avec date remplacée par la date du jour de validation.

### Numérotation

- Factures globales à partir de `FA-22975`.
- Les anciennes factures portant un numéro déjà repris sont remplacées lors de la validation d'une nouvelle facture du même numéro.
- Un numéro attribué n'est pas libéré si la nouvelle facture est supprimée.
- Les BL conservent leur numéro d'aperçu lorsqu'ils rejoignent une facture.

### PDF, impression et mise en page

- Export PDF et impression Windows des factures, BL, devis et avoirs.
- Pagination automatique et en-têtes répétés.
- BL au format A4 ou en deux exemplaires compacts par page.
- Mise en page personnalisable depuis `F7` : position, police, taille, gras et textes fixes.
- Raison sociale longue renvoyée automatiquement à la ligne.
- Totaux TVA affichés séparément pour 10 % et 20 %.

### Sauvegardes

- Base SQLite locale : `%LOCALAPPDATA%\GestionMsDos\gestion.db`.
- Sauvegarde complète sur clé USB dans un dossier `Sauvegarde_aaaa-MM-jj_HH-mm-ss-fff`.
- Restauration avec contrôle d'intégrité et confirmation avant remplacement des données.
- Les mises à jour de l'exécutable ne modifient jamais cette base.

## Installation

### Application prête à utiliser

Distribuer uniquement :

```text
MARTIN GESCOM.exe
```

L'exécutable est autonome : Windows 10/11 x64 n'a besoin ni du SDK .NET, ni d'une installation SQLite séparée.

La version publiée localement se trouve dans :

```text
artifacts\publish\win-x64\MARTIN GESCOM.exe
```

### Compilation autonome

```powershell
dotnet publish .\GestionMsDos.csproj `
  -c Release `
  -r win-x64 `
  --self-contained true `
  /p:PublishSingleFile=true `
  /p:IncludeNativeLibrariesForSelfExtract=true `
  /p:EnableCompressionInSingleFile=true `
  /p:DebugType=None `
  -o .\artifacts\publish\win-x64
```

## Raccourcis principaux

| Touche | Action |
| --- | --- |
| `F1` | Clients |
| `F12` | Articles |
| `F2` | Factures |
| `F3` | Bons de livraison |
| `F4` | Devis |
| `F5` | Avoirs |
| `F6` | Gestion des taux de TVA |
| `F7` | Mise en page PDF |
| `V` | Masquer / afficher les factures dans certains écrans |
| `Entrée` | Ouvrir le module ou valider selon l'écran |
| `Échap` | Retour / fermeture |

## Liaison comptable Oxygène

### Configuration

1. Configurer les comptes de vente par famille dans `[COMPTES] FAMILLES`.
2. Configurer les comptes de TVA dans `F6`.
3. L'export conserve exactement les comptes saisis dans MARTIN GESCOM : aucune conversion n'est effectuée.

### Export sur clé USB

`[EXPORT] COMPTA (USB)` crée un dossier :

```text
Compta_aaaa-MM-jj_HH-mm-ss\
```

avec :

- `ECRIT.CSV` : écritures Oxygène ;
- `CARACTERISTIQUES_COMPTES.CSV` : comptes au format `NUMCP;LIBCP` ;
- `manifest.json` : métadonnées de l'export.

Format `ECRIT.CSV` :

- 37 colonnes, de `CODSOC` à `NUMCP2` ;
- journal `VE` ;
- séparateur `;` ;
- décimale `,` ;
- dates `yyyyMMdd` ;
- encodage Latin-1 ;
- fin de ligne CRLF.

Les factures passent au débit du compte client `411 + code client`, puis au crédit des comptes de vente et de TVA. Un avoir inverse le sens.

### Import automatique dans Oxygène

L'outil autonome [Tools/OxygeneUsbImport](./Tools/OxygeneUsbImport) se copie à la racine de la clé USB. Il détecte les dossiers `Compta_*`, ouvre Oxygène, sélectionne **Import écritures format OXYGENE 1 fichier**, renseigne `ECRIT.CSV` et lance l'import.

`CARACTERISTIQUES_COMPTES.CSV` reste dans le lot pour documenter les comptes attendus. Si les comptes n'existent pas encore dans Oxygène, ils doivent être créés ou importés séparément avec le format **Import plan comptable format OXYGENE**.

Une fois l'import terminé, `.traite` est ajouté au dossier pour empêcher le double import.

```powershell
dotnet publish .\Tools\OxygeneUsbImport\OxygeneUsbImport.csproj `
  -c Release `
  -r win-x64 `
  --self-contained true `
  /p:PublishSingleFile=true `
  /p:IncludeNativeLibrariesForSelfExtract=true `
  /p:EnableCompressionInSingleFile=true `
  -o .\artifacts\OxygeneUsbImport\win-x64
```

## Mise à jour automatique

La version actuelle est indiquée dans la barre d'état du menu principal.

- Au démarrage, l'application vérifie la dernière release publiée sur [TheoMutel/martin-gescom](https://github.com/TheoMutel/martin-gescom).
- Le menu `[MAJ] RECHERCHER MISE À JOUR` force la vérification.
- L'archive attendue est `MARTIN-GESCOM-win-x64.zip`.
- L'empreinte SHA-256 est vérifiée avant installation.
- L'ancien exécutable est sauvegardé dans `%LOCALAPPDATA%\GestionMsDos\update-backup`.
- L'application se ferme, remplace uniquement son exécutable, redémarre et restaure l'ancienne version si le démarrage échoue.
- La base de données, les PDF, les réglages et les sauvegardes ne sont pas remplacés.
- Les erreurs de contrôle sont écrites dans `%LOCALAPPDATA%\GestionMsDos\update.log`.

Le dossier contenant `MARTIN GESCOM.exe` doit être accessible en écriture. Si l'application est placée dans `Program Files`, déplacer plutôt l'exécutable dans un dossier utilisateur.

## Développement

Prérequis :

- Windows 10 ou 11 x64 ;
- SDK .NET 10 ;
- Visual Studio 2022 ou VS Code avec C# Dev Kit.

```powershell
dotnet restore ".\MARTIN GESCOM.sln"
dotnet build ".\MARTIN GESCOM.sln" --no-restore
dotnet run --project .\GestionMsDos.csproj
```

Les tests de régression sans impression utilisent des bases temporaires :

```powershell
dotnet run --project .\Tools\PrintRegressionSmoke\PrintRegressionSmoke.csproj
```

Vérification de l'import articles :

```powershell
dotnet run --project .\Tools\ArticleCsvImport\ArticleCsvImport.csproj -- --verify
```

## Publication sur GitHub

Les releases utilisées par la mise à jour sont construites par [.github/workflows/release.yml](./.github/workflows/release.yml).

Publication par tag :

```powershell
git tag v2.0.1
git push origin v2.0.1
```

Le workflow produit :

- `MARTIN-GESCOM-win-x64.zip` ;
- `MARTIN-GESCOM-win-x64.sha256`.

Une publication manuelle est également possible depuis GitHub Actions avec le champ `version`.

## Structure du dépôt

- `Data/` : SQLite, dépôts et migrations ;
- `Domain/` : modèles métier ;
- `Forms/` : interface Windows Forms ;
- `Services/` : PDF, impression, comptabilité, sauvegarde et mises à jour ;
- `Tools/ArticleCsvImport/` : import / vérification du catalogue CSV ;
- `Tools/ComptaLink/` : surveillance USB sur le PC comptable ;
- `Tools/OxygeneUsbImport/` : import direct dans Oxygène ;
- `Tools/PrintRegressionSmoke/` : tests de régression ;
- `.github/workflows/release.yml` : construction des releases GitHub.
