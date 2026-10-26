# MARTIN GESCOM

Nouvelle application Windows de gestion locale, au style console MS-DOS. Ce projet est indépendant de l'ancien dossier `gestion-windows`.

## Première version

- Interface sombre à caractères verts, avec navigation clavier.
- Fichier clients : création, modification, suppression et recherche par code, nom, ville ou téléphone.
- Codes clients alphanumériques limités à 20 caractères. Raison sociale, adresse, code postal, ville, SIRET, e-mail, téléphone fixe, portable et IBAN requis. Les anciens codes alpha sont conservés.
- Fichier articles : création, modification, suppression et recherche par code, code famille, code-barres ou désignation.
- Codes articles alphanumériques de 16 à 20 caractères, code famille obligatoire et six tarifs. En saisie de ligne, `0 - Saisie libre` laisse le prix personnalisable ; `Tarif 1` à `Tarif 6` reprennent les colonnes enregistrées.
- Le bouton `F6 - Gestion TVA` permet de configurer quatre taux et leurs affectations comptables. Les taux enregistrés sont proposés pour chaque ligne de facture, BL, devis ou avoir; les valeurs initiales sont 20 %, 10 %, 0 % et 0 %.
- Création de bons de livraison, devis et avoirs.
- Chaque BL validé s'ajoute automatiquement à la facture brouillon de son client. Les BL suivants du même client rejoignent ce même dossier jusqu'à validation de la facture. Les BL ne sont donc pas facturés plusieurs fois.
- Une facture peut aussi être créée directement depuis le menu Factures, avec ses propres lignes, sans bon de livraison. Ces factures indépendantes coexistent avec le regroupement automatique des BL.
- Les factures, BL, devis et avoirs peuvent être modifiés par double-clic tant qu'ils sont en brouillon. La création et la modification ne génèrent pas de PDF. La validation avec F6 verrouille le document puis propose l'export PDF; l'export reste également disponible avec le bouton dédié. Les documents validés sont consultables/exportables, mais non modifiables.
- La séquence de facture n'avance qu'à la validation définitive. Le prochain numéro peut être réglé avec `F9`. Les frais de facturation globaux et leur taux de TVA se règlent avec `F8`.
- Export des factures, avoirs, devis et BL en PDF à partir du modèle fourni, avec archivage local des documents et de leurs lignes.
- La recherche dans la liste des documents fonctionne par numéro, code ou nom client, et code famille d'article; elle trouve ainsi les factures, BL, devis et avoirs correspondants.
- Le taux de TVA d'une ligne est choisi parmi les quatre taux configurés dans le menu dédié.
- Données conservées dans une base SQLite locale sous `%LOCALAPPDATA%\GestionMsDos\gestion.db`.
- `F1` ouvre les clients, `F12` les articles, `F2` les factures, `F3` les bons de livraison, `F4` les devis, `F5` les avoirs et `F6` la gestion des taux de TVA. Chaque type de document dispose de son propre menu et de sa propre liste. Les flèches choisissent un module et `Entrée` l'ouvre. Dans les listes clients/articles, `Entrée` modifie la ligne sélectionnée, `Inser` crée une fiche, `Suppr` supprime après confirmation et `Échap` revient en arrière.
- `V` masque l'écran ; une touche le réaffiche.
- Dans les listes documentaires, `Inser` crée une facture dans le menu Factures ou un BL dans le menu Bons de livraison, `F2` un devis, `F3` un avoir, `F4` regroupe les BL sélectionnés dans le brouillon du client et `F6` valide le brouillon sélectionné puis propose l'export PDF. Les factures brouillon se règlent avec `F8` et le prochain numéro avec `F9`. Un double-clic modifie un brouillon; le bouton PDF exporte le document sélectionné.
- La demande de duplication du BL sur une demi-page A4 n'est pas incluse ; le format PDF fourni reste inchangé.

## Installation et lancement

### Prérequis

- Windows 10 ou Windows 11.
- SDK .NET 10. Le SDK installe également le runtime nécessaire.
- Visual Studio 2022 avec la charge de travail **Développement Desktop .NET** est facultatif si vous utilisez la ligne de commande.

Vérifiez l'installation du SDK dans PowerShell :

```powershell
dotnet --list-sdks
```

Si .NET 10 n'apparaît pas, installez le SDK .NET 10 depuis [dotnet.microsoft.com/download/dotnet/10.0](https://dotnet.microsoft.com/download/dotnet/10.0), puis rouvrez PowerShell.

### Depuis une copie téléchargée ou clonée

Ouvrez PowerShell dans le dossier qui contient `GestionMsDos.csproj`, puis restaurez les dépendances NuGet :

```powershell
dotnet restore .\GestionMsDos.csproj
```

Lancez ensuite l'application :

```powershell
dotnet run --project .\GestionMsDos.csproj
```

Pour créer une compilation autonome de débogage :

```powershell
dotnet build .\GestionMsDos.csproj
```

L'exécutable compilé se trouve dans `bin\Debug\net10.0-windows\GestionMsDos.exe`.

### Depuis Visual Studio

Ouvrez `GestionMsDos.csproj` dans Visual Studio 2022, laissez NuGet restaurer les dépendances, puis démarrez avec `F5` ou `Ctrl+F5`.

Les données applicatives sont conservées localement sous `%LOCALAPPDATA%\GestionMsDos\gestion.db`.

## À venir

La vente comptant, les paramètres d'en-tête, la sauvegarde/restauration et l'export comptable restent à développer.
