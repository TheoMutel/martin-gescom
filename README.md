# MARTIN GESCOM

Nouvelle application Windows de gestion locale, au style console MS-DOS. Ce projet est indépendant de l'ancien dossier `gestion-windows`.

## Première version

- Interface sombre à caractères verts, avec navigation clavier.
- Fichier clients : création, modification, suppression et recherche par code, nom, ville ou téléphone.
- Seul le code client est obligatoire. Les autres informations client (raison sociale, adresse, coordonnées, e-mail, SIRET et IBAN) sont facultatives. Les codes clients acceptent espaces et caractères spéciaux et sont limités à 20 caractères. Les anciens codes alpha sont conservés.
- Fichier articles : création, modification, suppression, recherche par code, code famille, code-barres ou désignation, et import CSV. L'import met à jour les articles de même code et conserve l'ensemble des colonnes du fichier source dans la base.
- Un import peut aussi être lancé en ligne de commande : `dotnet run --project .\Tools\ArticleCsvImport\ArticleCsvImport.csproj -- .\ARTICLE.csv`. La commande `dotnet run --project .\Tools\ArticleCsvImport\ArticleCsvImport.csproj -- --verify` contrôle les totaux et les clés étrangères.
- Codes articles libres (espaces et caractères spéciaux autorisés), obligatoires et limités à 20 caractères, code famille obligatoire et six tarifs. En saisie de ligne, `Saisie libre` laisse le prix personnalisable ; `Tarif 1` à `Tarif 6` reprennent les colonnes enregistrées. Les prix acceptent la virgule ou le point décimal.
- Dans les documents, la saisie du code client ou article propose les codes correspondants. En cas de plusieurs correspondances, il faut sélectionner le bon élément. Un code article absent du catalogue peut être saisi directement dans une facture, un BL, un devis ou un avoir. À l'enregistrement du brouillon, l'application propose la fiche complète de chaque nouvel article, l'une après l'autre, préremplie avec les informations de la ligne. `Ne pas enregistrer` permet de passer un article sans bloquer le document.
- Le bouton `F6 - Gestion TVA` permet de configurer quatre taux et leurs affectations comptables. Les taux enregistrés sont proposés pour chaque ligne de facture, BL, devis ou avoir; les valeurs initiales sont 20 %, 10 %, 0 % et 0 %.
- Création de bons de livraison, devis et avoirs.
- Chaque BL validé s'ajoute automatiquement à la facture brouillon de son client. Les BL suivants du même client rejoignent ce même dossier jusqu'à validation de la facture. Les BL ne sont donc pas facturés plusieurs fois.
- L'état d'un BL validé affiche explicitement `Validé`, avec la précision `Facturé`, `Dans brouillon` ou `À facturer` selon son avancement.
- Une facture peut aussi être créée directement depuis le menu Factures, avec ses propres lignes, sans bon de livraison. Ces factures indépendantes coexistent avec le regroupement automatique des BL.
- Les factures, BL, devis et avoirs peuvent être modifiés par double-clic tant qu'ils sont en brouillon. Dans chaque liste, le bouton `Modifier suffixe brouillon` ou le double-clic sur le numéro permet de modifier uniquement les chiffres après le dernier tiret; le préfixe reste inchangé. Fermer la fenêtre d'édition d'un brouillon avec la croix enregistre ses changements; le bouton Annuler abandonne la saisie. La création et la modification ne génèrent pas de PDF. La validation avec F6 verrouille le document puis propose l'export PDF; l'export reste également disponible avec le bouton dédié. Les documents validés sont consultables/exportables, mais non modifiables.
- Les prochains numéros de facture sont globaux et sans année (`FA-00001`); les numéros déjà validés conservent leur format historique. La séquence s'incrémente automatiquement à la validation définitive.
- Export des factures, avoirs, devis et BL en PDF à partir du modèle fourni, avec archivage local des documents et de leurs lignes.
- Les factures affichent le code client, masquent le SIRET et le portable, et mettent le montant TTC en gras. Le bouton `F7 - Police / taille PDF` règle la police et la taille avec un aperçu; ces réglages s'appliquent aux PDF et à l'impression. Le bouton `Imprimer` d'un brouillon de facture, BL, devis ou avoir ouvre la boîte de dialogue d'impression Windows.
- La recherche dans la liste des documents fonctionne par numéro, code ou nom client, et code famille d'article; elle trouve ainsi les factures, BL, devis et avoirs correspondants.
- Le taux de TVA d'une ligne est choisi parmi les quatre taux configurés dans le menu dédié.
- Données conservées dans une base SQLite locale sous `%LOCALAPPDATA%\GestionMsDos\gestion.db`.
- `F1` ouvre les clients, `F12` les articles, `F2` les factures, `F3` les bons de livraison, `F4` les devis, `F5` les avoirs, `F6` la gestion des taux de TVA et `F7` les réglages de police et taille PDF. Chaque type de document dispose de son propre menu et de sa propre liste. Les flèches choisissent un module et `Entrée` l'ouvre. Dans les listes clients/articles, `Entrée` modifie la ligne sélectionnée, `Inser` crée une fiche, `Suppr` supprime après confirmation et `Échap` revient en arrière.
- `V` masque l'écran ; une touche le réaffiche.
- Dans les listes documentaires, `Inser` crée une facture dans le menu Factures ou un BL dans le menu Bons de livraison, `F2` un devis, `F3` un avoir, `F4` regroupe les BL sélectionnés dans le brouillon du client et `F6` valide le brouillon sélectionné puis propose l'export PDF. Un double-clic modifie un brouillon; le bouton PDF exporte le document sélectionné.
- La demande de duplication du BL sur une demi-page A4 n'est pas incluse ; le format PDF fourni reste inchangé.

## Installation et lancement

### Exécutable autonome Windows x64 (sans SDK à installer)

La publication autonome regroupe l'application, le runtime .NET 10 et la bibliothèque native SQLite dans un exécutable. Le PC cible n'a donc besoin ni du SDK/runtime .NET, ni d'une installation séparée de SQLite. L'application crée sa base de données locale au premier démarrage.

Depuis PowerShell, dans le dossier du projet, générez le fichier :

```powershell
dotnet publish .\GestionMsDos.csproj -p:PublishProfile=Standalone-win-x64
```

Après publication, distribuez uniquement `artifacts\publish\win-x64\MARTIN GESCOM.exe`. Il suffit de copier ce fichier sur un PC Windows 10/11 64 bits et de le lancer. Les données restent dans `%LOCALAPPDATA%\GestionMsDos\gestion.db`, indépendamment du dossier de l'exécutable.

Cette version est un exécutable autonome, pas un assistant d'installation Windows : elle ne crée pas de raccourci dans le menu Démarrer et ne propose pas de désinstallation. Pour compiler ou modifier le projet, les prérequis de développement ci-dessous restent nécessaires.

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

L'exécutable de développement compilé se trouve dans `bin\Debug\net10.0-windows\MARTIN GESCOM.exe`.

### Depuis Visual Studio

Ouvrez `GestionMsDos.csproj` dans Visual Studio 2022, laissez NuGet restaurer les dépendances, puis démarrez avec `F5` ou `Ctrl+F5`.

Les données applicatives sont conservées localement sous `%LOCALAPPDATA%\GestionMsDos\gestion.db`.

## À venir

La vente comptant, les paramètres d'en-tête, la sauvegarde/restauration et l'export comptable restent à développer.
