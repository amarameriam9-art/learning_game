# عبقرينو (Abqarino) — Pixel Adventure (ASP.NET Core MVC 8)

Jeu éducatif d'aventure en labyrinthe pour les enfants de 6 à 14 ans. Le joueur se déplace réellement dans une grille, découvre des coffres de mission, répond aux questions puis rejoint la porte de sortie.

## Nouveau parcours (thème sombre « Aventure néon »)

1. **Pseudo** : l'enfant choisit un pseudo parmi des propositions (aucune saisie, bouton « Autres pseudos »). Les héros déjà créés sur l'appareil sont retrouvés en un clic.
2. **Profil** : tranche d'âge, classe (1ère → 9ème année) et **2 à 3 mondes maximum**.
3. **Tableau de bord** : niveau/XP, pièces, statistiques, coffre et défi du jour, badges, bons cadeaux, historique, boutique de héros et bulletin scolaire.
4. **Jeu** : labyrinthe néon animé, questions, cœurs, étoiles, sons et musique.
5. **Résultats** : XP, pièces, nouveaux badges, niveau gagné, bon cadeau (serveur).

### Pack scolaire Premium (essai gratuit 7 jours puis abonnement)
- Le premier clic sur « Commencer l'essai gratuit » démarre **7 jours** gratuits (sans carte, un seul essai par appareil). Ensuite, le pack est verrouillé tant qu'un code d'activation n'a pas été saisi.
- L'état (essai / actif / expiré) est vérifié **côté serveur** (`Services/SubscriptionService.cs`, cookie anonyme `abq_device`, fichiers `Data/subscriptions.json` et `Data/premium-codes.json`). `/Home/Start` refuse (HTTP 402) tout `schoolPack` sans essai ou abonnement actif.
- Paiement : renseigner `Premium:CheckoutUrl` (lien de paiement Konnect / Flouci / Paymee / D17…) et `Premium:PriceLabel`. Après paiement, générer un code et l'envoyer au parent :
  `curl -X POST "https://votre-site/Premium/Generate?days=30" -H "X-Admin-Key: <Premium:AdminKey>"`
  (définir `Premium__AdminKey` en variable d'environnement, 12 caractères minimum ; sans clé, la génération est désactivée).
- Contenu du pack : correspondance monde → matière dans `wwwroot/js/rewards.js` (`SUBJECTS`), liste des mondes scolaires dans `GameService.ValidateRequest`.

### Questions générées par l'IA (vérifiées ensuite par l'enseignant)
- Espace enseignant → carte « 🤖 Générer des questions avec l'IA » : langue, matière, classes, difficulté, nombre (1 à 10), chapitre.
- Les questions générées **entrent tout de suite dans le jeu** (`Source = "ai"`, `TeacherStatus = "pending"`, badge 🤖 IA dans la liste). L'enseignant les vérifie ensuite : **Valider**, ou **Rejeter** (la question disparaît du jeu).
- Contrôles automatiques avant ajout : JSON valide, 3 réponses distinctes dont une seule correcte, bonne langue, pas de doublon ; la position de la bonne réponse est mélangée.
- Fournisseur d'IA (`Ai:Provider`) : **Gemini** (niveau gratuit de Google AI Studio) par défaut, ou **Anthropic** (Claude, payant). Clé en variable d'environnement, côté serveur uniquement : `Gemini__ApiKey` ou `Anthropic__ApiKey`. Modèles : `Gemini:Model` (défaut `gemini-3.5-flash`) et `Anthropic:Model`. Limite `Ai:DailyLimit` (30 générations/jour).
- Pour ne servir QUE les questions validées, mettre `Content:RequireTeacherValidation` à `true`.
- Code : `Services/QuestionGenerator.cs`, route `POST /Teacher/Api/Generate` dans `TeacherController`.

### Sons
Aucun fichier audio : effets et musique sont synthétisés (Web Audio API) dans `wwwroot/js/audio.js`. Boutons 🎵 et 🔊 séparés ; le son démarre au premier clic (règle des navigateurs).

### Récompenses
Stockées dans le navigateur (`localStorage`, clé `mmk2_store`), sans donnée personnelle envoyée. Logique dans `wwwroot/js/rewards.js`.

## Architecture

- Présentation : ASP.NET Core MVC, Razor Views, CSS et JavaScript.
- Métier : `GameService` et `MazeEngine`.
- Données : `JsonContentRepository` et fichiers JSON dans `Data/`.

## Lancer le projet

Prérequis : SDK .NET 8.

```bash
dotnet restore
dotnet run --urls "http://localhost:5000"
```

Ouvrir ensuite http://localhost:5000.

## Fichiers importants

- `wwwroot/js/game.js`, `rewards.js`, `audio.js`, `i18n.js`, `maze-render.js` et `wwwroot/css/dark-adventure.css` : interface.

- `Services/MazeEngine.cs` : génération du labyrinthe et BFS.
- `Services/GameService.cs` : sélection des missions, réponses, cœurs, étoiles et fin de parcours.
- `Controllers/HomeController.cs` : endpoints AJAX du jeu.
- `wwwroot/js/maze-render.js` : rendu et déplacements dans le labyrinthe.
- `wwwroot/js/game.js` : interface, questions et progression.
- `Data/missions.json` : banque de questions.

## Notes de validation

Les scripts JavaScript ont été vérifiés avec `node --check`. Le SDK .NET n'étant pas disponible dans l'environnement de préparation, la compilation et le test de lancement ASP.NET Core doivent encore être effectués dans Visual Studio 2022 ou avec `dotnet build` sur une machine équipée du SDK .NET 8.

Pour configurer l'espace enseignant et les signatures HMAC, définir les variables d'environnement `Teacher__AccessCode` (au moins 6 caractères) et `Security__HmacKey` (secret aléatoire long). Sans clé HMAC configurée, une clé éphémère est générée au démarrage : les signatures ne sont donc pas conservées après redémarrage. Pour une mise en production, ajouter une persistance durable des sessions et renforcer la validation des déplacements côté serveur.


## Refonte visuelle et profil joueur (2026-12)

- Nouvelle identité visuelle « Modern Adventure » : interface claire, couleurs douces et vives, panneaux arrondis, boutons lisibles et mise en page mobile.
- Écran de bienvenue : saisie obligatoire d’un pseudo (2 à 20 caractères) avant de lancer une partie. Le pseudo est transmis à l’API de création de session.
- Espace enseignant activé par défaut en développement.
- Code enseignant initial : `MazeMind2026!` (à modifier impérativement avant tout déploiement public, idéalement via la variable d’environnement `Teacher__AccessCode`).

L’espace enseignant reste protégé par une connexion et un cookie sécurisé ; « activé » signifie que la configuration d’accès est présente, pas que l’espace est public.


## Correction du classement des questions (2026-12-04)

- Chaque question affiche maintenant systématiquement le domaine sélectionné, dans les trois langues.
- Les questions sont servies par blocs : toutes les questions d'un domaine sont présentées avant de passer au domaine suivant, dans l'ordre choisi par l'enfant.
- Le tri global par difficulté ne mélange plus les domaines ; la difficulté est priorisée à l'intérieur de chaque domaine.
- Suppression du remplacement silencieux par « Culture générale » lorsqu'un domaine est vide. En mode normal, le complément éventuel se fait uniquement avec des questions du même domaine adaptées à l'âge. Le mode scolaire reste strict sur la classe et l'âge.

## Génération IA au démarrage d'une partie

Le démarrage (`POST /Home/Start`) vérifie maintenant, pour chaque domaine sélectionné, qu'il existe assez de questions IA jouables pour la langue, l'âge et éventuellement la classe de l'enfant. Si la banque est insuffisante, le serveur appelle le même `QuestionGenerator` que l'espace enseignant, puis ajoute les nouvelles questions à `Data/missions.json` avant de démarrer la partie. Les prochaines parties réutilisent ces questions et ne rappellent pas l'IA tant que le stock est suffisant.

Le jeu privilégie les questions `Source = "ai"` et utilise exclusivement ces questions pour un domaine lorsqu'il en existe assez. Les questions sont toujours séparées par domaine. Le générateur conserve les fournisseurs configurés (`Gemini` ou `Anthropic`) et la limite quotidienne `Ai:DailyLimit`. Il faut donc configurer une clé API côté serveur (`Gemini__ApiKey` ou `Anthropic__ApiKey`) pour les domaines qui nécessitent une nouvelle génération.

Les questions générées automatiquement sont enregistrées avec `TeacherStatus = "pending"`, comme celles produites depuis l'espace enseignant. Avec la configuration actuelle `Content:RequireTeacherValidation = false`, elles sont immédiatement jouables et restent à vérifier dans l'espace enseignant. Si cette option est passée à `true`, elles devront être validées avant de pouvoir être utilisées par les enfants.


## Questions IA et démarrage rapide

Les questions IA sont générées depuis l'espace enseignant (`/Teacher`, endpoint `/Teacher/Api/Generate`) puis enregistrées dans `Data/missions.json`. Le démarrage d'une partie (`/Home/Start`) ne contacte plus Gemini/Claude et ne bloque donc plus l'enfant pendant la génération. Le jeu sélectionne d'abord les questions IA existantes du domaine et de la langue choisis. Si le stock IA est insuffisant, il complète avec les questions déjà présentes dans la banque du même domaine. Pour rendre les questions IA disponibles, l'enseignant doit les générer au préalable ; elles sont réutilisées aux parties suivantes.


## Espace Parent (nouveau)

- Accès : `/Parent`
- Création de compte parent par email et mot de passe (10 caractères minimum).
- Un compte parent peut enregistrer plusieurs profils enfants avec leur pseudo et leur âge.
- Les enfants conservent leur parcours actuel : choix d'un pseudo, sans email ni mot de passe.
- Pour rattacher automatiquement une partie à un enfant, le parent doit être connecté sur le même navigateur/appareil ; l'enfant choisit exactement le pseudo et l'âge enregistrés dans l'espace Parent.
- Les comptes et rapports sont stockés dans `Data/parent-accounts.json` (mots de passe hachés avec ASP.NET Identity PasswordHasher). Prévoir une sauvegarde et protéger ce fichier comme toute donnée privée.
- Les parties sont enregistrées à la fin du labyrinthe ou à l'épuisement des cœurs.

Le projet utilise ASP.NET Core 8. Restaurer les packages et compiler avec le SDK .NET 8 avant déploiement. En production, activer HTTPS et configurer une clé persistante pour la protection des cookies.


### Démarrage instantané
Un pack initial de questions générées par IA est inclus dans Data/missions.json pour les 18 domaines et les 3 langues. Le lancement utilise immédiatement le stock disponible, même si le préchargement complémentaire n’est pas terminé. La génération IA continue en arrière-plan et enrichit le stock pour les prochaines parties.


### Banque fixe de questions
Les anciennes questions fixes ont été retirées. Abqarino utilise uniquement des exercices générés par IA, associés à une matière scolaire et à une classe précise (1ère à 9ème année). Le jeu ne remplace jamais une question manquante par une devinette, une question de culture générale ou une question d’un autre niveau. Une clé API Gemini ou Anthropic est nécessaire pour préparer le stock scolaire.


### Banque fixe de questions
Les anciennes questions fixes ont été retirées. Abqarino utilise uniquement des exercices générés par IA, associés à une matière scolaire et à une classe précise (1ère à 9ème année). Le jeu ne remplace jamais une question manquante par une devinette, une question de culture générale ou une question d’un autre niveau. Une clé API Gemini ou Anthropic est nécessaire pour préparer le stock scolaire.


### Banque fixe de questions
Les anciennes questions fixes ont été retirées. Abqarino utilise uniquement des exercices générés par IA, associés à une matière scolaire et à une classe précise (1ère à 9ème année). Le jeu ne remplace jamais une question manquante par une devinette, une question de culture générale ou une question d’un autre niveau. Une clé API Gemini ou Anthropic est nécessaire pour préparer le stock scolaire.


### Banque fixe de questions
Les anciennes questions fixes ont été retirées. Abqarino utilise uniquement des exercices générés par IA, associés à une matière scolaire et à une classe précise (1ère à 9ème année). Le jeu ne remplace jamais une question manquante par une devinette, une question de culture générale ou une question d’un autre niveau. Une clé API Gemini ou Anthropic est nécessaire pour préparer le stock scolaire.


### Banque fixe de questions
Les anciennes questions fixes ont été retirées. Abqarino utilise uniquement des exercices générés par IA, associés à une matière scolaire et à une classe précise (1ère à 9ème année). Le jeu ne remplace jamais une question manquante par une devinette, une question de culture générale ou une question d’un autre niveau. Une clé API Gemini ou Anthropic est nécessaire pour préparer le stock scolaire.


### Banque fixe de questions
Les anciennes questions fixes ont été retirées. Abqarino utilise uniquement des exercices générés par IA, associés à une matière scolaire et à une classe précise (1ère à 9ème année). Le jeu ne remplace jamais une question manquante par une devinette, une question de culture générale ou une question d’un autre niveau. Une clé API Gemini ou Anthropic est nécessaire pour préparer le stock scolaire.

### Rotation et réapprovisionnement des questions
Les identifiants des questions déjà présentées sont conservés dans `Data/mission-usage.json`. Le jeu privilégie les questions non encore vues. Lorsque le stock non utilisé d'un domaine et d'une langue passe sous 10, un service en arrière-plan demande un nouveau lot de 10 questions à l'IA. Cette génération n'est jamais appelée par l'action de démarrage d'une partie.


ADAPTATION PAR AGE (CORRECTION)
- 6-8 ans : classes 1-3, banque de difficulté 1.
- 9-11 ans : classes 4-6, banque de difficulté 2.
- 12-14 ans : classes 7-9, banque de difficulté 3.
- La sélection filtre toujours simultanément l’âge et la classe, y compris hors Pack scolaire.
- Les nouvelles questions IA sont générées par tranche d’âge/classe et reçoivent les mêmes bornes d’âge.


## Banque de questions scolaires (classes 1 à 9)

Le générateur IA utilise maintenant un guide de progression pédagogique par classe et exige un numéro de classe exact pour chaque question. Les questions générées sont enregistrées sur une seule classe (GradeMin = GradeMax). Les indices et explications doivent décrire une démarche d'apprentissage. Les questions de la banque initiale sont conservées pour assurer le démarrage immédiat, mais apparaissent désormais « à valider » dans l'espace enseignant : elles sont un stock de transition et non une validation officielle du programme tunisien. Voir `README-QUESTIONS-IA.txt` pour les limites et la configuration.
