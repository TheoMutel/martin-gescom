# MARTIN GESCOM 3

MARTIN GESCOM est une application Windows locale de gestion commerciale, pensée pour une utilisation au clavier et distribuée sous forme d'un exécutable autonome. Elle gère les clients, les articles, les factures, les bons de livraison, les devis, les avoirs, les ventes comptant, les PDF et la liaison comptable Oxygène.

## Version 3 : Import Oxygène

- Export FEC standard en 18 colonnes avec séparateur `PIPE`, tout en conservant le journal `VE`.
- Conversion automatique des anciens lots `ECRIT.CSV` vers `FEC.CSV`.
- Sélection directe du format **Import écritures format FEC** dans Oxygène 11.06.
- Validation automatique des étapes Oxygène : exécution, confirmation, popup de quantité, compte-rendu final et confirmation d'import.
- Le marqueur `.traite` n'est créé qu'après la fin réelle de l'import Oxygène.
- `ECRIT.CSV` et `COMPT.CSV` restent présents pour compatibilité et référence.

## Fonctionnalités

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

- `FEC.CSV` : fichier des écritures comptables au format FEC standard ;
- `ECRIT.CSV` : écritures Oxygène ;
- `COMPT.CSV` : plan comptable au format complet Oxygène (56 colonnes) ;
- `manifest.json` : métadonnées de l'export.

Format `FEC.CSV` :

- 18 colonnes standard, de `JournalCode` à `Idevise` ;
- séparateur `|` ;
- journal `VE` ;
- dates `yyyyMMdd` ;
- décimales avec point ;
- encodage Latin-1 ;
- fin de ligne CRLF.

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

L'outil autonome [Tools/OxygeneUsbImport](./Tools/OxygeneUsbImport) se copie à la racine de la clé USB. Il détecte les dossiers `Compta_*`, ouvre Oxygène, sélectionne **Import écritures format FEC**, renseigne `FEC.CSV` en mode `PIPE` et lance l'import. Ce format crée ou met à jour les comptes à partir du FEC. Pour un ancien lot ne contenant que `ECRIT.CSV`, il génère automatiquement `FEC.CSV` avant l'import.

`COMPT.CSV` reste dans le lot comme référence complète du plan comptable ; le format FEC gère directement la création des comptes lors de l'import des écritures.

Une fois l'import terminé, `.traite` est ajouté au dossier pour empêcher le double import.
L'outil attend également la confirmation finale « L'importation est terminée » avant d'afficher son propre message de réussite.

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
git tag v3.0.0
git push origin v3.0.0
```

Le workflow produit :

- `MARTIN-GESCOM-win-x64.zip` ;
- `MARTIN-GESCOM-win-x64.sha256` ;
- `OxygeneUsbImport-win-x64.zip`.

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
