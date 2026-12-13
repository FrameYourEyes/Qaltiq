# Qaltiq

**Precision. Speed. Simplicity.**

Calculatrice Windows hors connexion, en français et en anglais. Le moteur .NET indépendant de WPF partage les calculs, conversions, opérations binaires et règles calendaires.

## Utilisation

- **Standard, scientifique et combinée** — éditeur modifiable, résultat séparé, aperçu, répétition de l’opération et DEG/RAD/GRAD. **2nd** affiche les fonctions scientifiques secondaires.
- **Historique et mémoire** — panneaux rétractables, entrées réutilisables et modifiables, recherche, favoris, épingles, notes et import/export. Le menu **⋯** affiche les actions avancées. Les mémoires sont nommables dans leur panneau.
- **Programmeur, graphique, conversions et dates** — passez d’un mode à l’autre dans le sélecteur. En graphique, saisissez une fonction de `x` par ligne. La molette zoome et le glisser déplace le tracé. Les conversions calculent à la volée et le bouton **Enregistrer** ajoute le résultat à leur historique.
- **Clavier** — Entrée valide, Échap efface, Ctrl+H ouvre l’historique, Ctrl+M la mémoire et Ctrl+1 à Ctrl+7 changent de mode. Les raccourcis d’actions sont modifiables dans les paramètres. Les raccourcis d’édition restent natifs.
- **Apparence** — le thème automatique adopte Liquid Glass en clair ou en sombre selon Windows. Le thème Liquid Glass fixe la variante claire. Les thèmes classiques et personnalisé restent disponibles dans les paramètres. Le flou d’arrière-plan utilise l’acrylique système sur Windows 11 22H2 ou ultérieur lorsqu’il est autorisé. Le rendu conserve des surfaces givrées en mode opaque.

## Conventions de calcul

- La virgule et le point sont des séparateurs décimaux. Utilisez `;` entre arguments et `E` pour la notation scientifique. Exemples `log(81;3)`, `root(-27;3)`, `frac(1;4)`, `2(3+4)` et `sin(30°)`.
- Une puissance s’associe à droite. `-2^2` vaut −4. À priorité égale, les autres opérations binaires s’associent à gauche, y compris les multiplications implicites. Les postfixes `!`, `%`, `²`, `°` ont priorité sur les opérations binaires.
- `x%` vaut `x/100`. Pour une addition ou soustraction dont l’opérande droit est un pourcentage, il s’applique à l’opérande gauche. `200+10%` vaut 220 et `200×10%` vaut 20. La répétition garde l’opérande numérique déjà évalué.
- Les opérations décimales courantes utilisent `decimal`. Les entiers et factorielles appropriés utilisent `BigInteger`. Les fonctions transcendantes et certaines opérations mixtes ou hors échelle décimale utilisent `double`. Les résultats approchés s’affichent avec 1 à 17 chiffres significatifs. Les fractions sont saisies et évaluées comme des divisions numériques. `round` arrondit les moitiés au pair. `c0` vaut 299 792 458 m/s et `g0` vaut 9,80665 m/s².
- Les expressions sont limitées à 4 096 caractères, la profondeur d’évaluation à 64, les factorielles à 1 000 et la taille des résultats entiers à 14 000 bits. Les tirages `rand()` sont reproductibles depuis la graine enregistrée dans l’historique.
- Le mode programmeur utilise le complément à deux pour les entiers signés. Les décalages à droite signés propagent le signe. Les décalages à gauche hors plage produisent une erreur.
- Les dates utilisent le calendrier grégorien de .NET. Les mois et années sont décomptés avant les jours. Un jour absent dans le mois cible est ramené à sa fin.
- Le graphique échantillonne l’intervalle visible puis cherche les changements de signe par dichotomie. Les discontinuités sont filtrées par domaine et interpolation. Une racine tangente hors échantillon, une oscillation rapide ou une discontinuité très fine peut être manquée. Les coordonnées sont des approximations.

## Données

Les préférences, l’historique et la mémoire se trouvent dans `%LOCALAPPDATA%\Qaltiq\workspace.json`. Le stockage versionné utilise remplacement atomique et récupération par copie précédente. L’historique conserve jusqu’à 2 000 entrées et la mémoire jusqu’à 64 valeurs. Désactiver l’historique efface ses copies locales. Il n’y a ni compte, ni télémétrie, ni dépendance réseau à l’exécution.

## Compiler et livrer

Sur Windows x64, avec le SDK .NET 10 LTS et PowerShell 7.

```powershell
./scripts/Build.ps1
./scripts/Publish.ps1 -InnoSetup (./scripts/Get-InnoSetup.ps1)
```

- Portable autonome — `artifacts/win-x64/Qaltiq.exe`
- Installation par utilisateur et désinstallation — `artifacts/installer/Qaltiq-Setup.exe`

Pour mettre Qaltiq à jour, lancez le nouvel installateur sur l’installation existante. Il reprend le dossier déjà utilisé et remplace l’application. Laissez **Conserver mes paramètres Qaltiq** cochée pour conserver vos réglages. Décochez-la pour rétablir les réglages par défaut au prochain lancement. L’historique, les favoris et les valeurs mémorisées sont conservés dans les deux cas.

Le workflow Windows publie les mêmes fichiers dans l’artefact `Qaltiq-win-x64`. L’exécutable inclut le runtime et peut extraire des composants natifs dans le cache d’exécution .NET. Cible Windows 11 x64 et éditions x64 de Windows 10 prises en charge par le runtime. Les exécutables non signés peuvent déclencher un avertissement SmartScreen. [Compatibilité Windows de .NET](https://learn.microsoft.com/dotnet/core/install/windows)

Dépendances de construction et test — [runtime .NET](https://github.com/dotnet/runtime), [WPF](https://github.com/dotnet/wpf) et [Microsoft Test Platform](https://github.com/microsoft/vstest) sous MIT, [xUnit.net](https://github.com/xunit/xunit) sous Apache-2.0, et [Inno Setup](https://jrsoftware.org/inno-setup) selon sa licence. Qaltiq utilise les polices disponibles dans Windows et ne les redistribue pas.
