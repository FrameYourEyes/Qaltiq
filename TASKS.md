# État et reprise

- P0 et P1 intégrés dans la branche de départ. Le cœur testable reste indépendant de WPF. Le PNG officiel et toutes les déclinaisons sont dans `assets/branding`.
- À vérifier sur du matériel réel avant diffusion large — Windows 10 pris en charge, changements de DPI entre écrans à 100 / 125 / 150 / 200 %, lecteurs d’écran et saisie sur claviers AZERTY et QWERTY.
- L’éditeur stocke du texte, avec la notation `frac(a;b)` et les puissances `^` / `²`. Un rendu mathématique structuré et le calcul rationnel exact sont des améliorations distinctes.
- Affiner le tracé pour les racines tangentes et les courbes très oscillantes. Les méthodes actuelles et leurs limites figurent dans README.md.
- Compiler, tester et vérifier les artefacts avec les commandes du README. Pour toute diffusion signée, configurer la signature et l’horodatage après validation par le propriétaire.
