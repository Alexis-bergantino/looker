# Looker

Petite appli Windows native qui suit tes stats Valorant et celles des joueurs de tes parties, en consommant presque rien pendant que tu joues.

## Installer

Télécharge **dist/LookerSetup.exe** (ou la dernière *Release* du dépôt) et lance-le. Pas besoin de droits administrateur, sauf si .NET 10 doit être installé :

- installe Looker dans `%LOCALAPPDATA%\Programs\Looker`, avec un raccourci dans le menu Démarrer (recherche Windows) et, au choix, sur le bureau ;
- l'inscrit dans **Paramètres > Applications > Applications installées** : *Modifier* lance la réparation / mise à jour, *Désinstaller* le retire ;
- relancer l'installateur quand Looker est déjà installé propose **Réparer / mettre à jour** ou **Désinstaller** (avec l'option d'effacer aussi l'historique et les réglages).

Looker a besoin du **.NET 10 Desktop Runtime** (Microsoft) ; s'il manque, l'installateur le télécharge et l'installe, et Windows demande alors une autorisation.

Pour reconstruire l'installateur : `dotnet build ValoTracker -c Release` puis `dotnet publish Installer -c Release -o dist`.

## Lancer (développement)

Double-clic sur le raccourci **Looker** du bureau. Pour recompiler :

```powershell
cd "C:\Users\alexi\Documents\projet valo\ValoTracker"
dotnet build -c Release
.\bin\Release\net10.0-windows\Looker.exe
```

Fermer la fenêtre la range dans la zone de notification (clic droit sur l'icône > Quitter).

## Onglets

- **Partie en cours** : dès la sélection d'agent, chaque joueur avec son agent, son rang de l'acte en cours, son pic, son win rate et ses 3 agents qui gagnent le plus (sur ses 10 dernières parties classiques), plus ton bilan passé avec ou contre lui, et ses skins : survole la colonne Skins pour voir ceux de toutes ses armes, clique pour garder le panneau ouvert (il se déplace, et se ferme avec ✕, Échap ou un second clic).
  Badges : **DUO / TRIO / GROUPE** (joueurs qui jouent ensemble) et **SMURF ?** (compte de niveau 50 ou moins avec un K/D ≥ 1,5 ou un ACS ≥ 280 sur ses dernières parties).
- **10 dernières** : tuiles (rang, victoires, K/D, K/D/A, ACS, ADR, headshots, agent favori) + la liste des parties. Clic sur une partie = tableau des scores.
- **Progression** : courbe du RR sur tes dernières parties classées (survol = détail de chaque partie), RR gagné ou perdu, bilan, meilleur rang atteint. **Objectif de rang** : choisis un rang, Looker estime les victoires qu'il te manque d'après ton RR moyen par victoire et ton rythme récent.
  **Ta forme** : K/D, ACS et headshots partie après partie, avec la tendance sur 5 parties.
  **Objectifs** : ce que tu vises cette semaine (headshots, K/D, ACS, victoires, parties), avec une barre de progression.
  **Battle pass** : niveau, XP restante, XP par jour à tenir, et le niveau où ton rythme actuel t'amène.
  **Meilleurs moments** : win rate selon l'heure, le jour et après deux défaites d'affilée.
- **Cartes** : win rate, rounds gagnés en attaque et en défense, bilan, K/D, ACS et HS% sur chaque carte, filtrable par mode. Un clic sur une carte ouvre son plan avec les endroits où tu meurs et où tu fais tes kills, en attaque et en défense.
- **Stats** : premiers kills et premières morts, clutchs, multikills, records, comparaison avec l'acte précédent, kills et tirs à la tête par arme, meilleurs duos, win rate selon l'achat (pistol, éco, achat partiel, full buy), bilan de la semaine.
- **Boutique** : tes skins du jour et le marché nocturne, lus avec Valorant ou le Riot Client seul, puis gardés jusqu'au renouvellement. Une notification Windows prévient quand un skin de ta liste est en vente (Looker ouvert ou réduit près de l'horloge). Il lit la boutique, il n'achète rien.
- **Détail d'une partie** (clic dans 10 dernières ou Historique) : scores, round par round, tes duels, et une image à coller sur Discord avec tes stats seulement.
- **Agents** : parties, win rate, bilan, K/D, ACS, ADR et HS% avec chaque agent (sans le combat à mort), filtrable par mode.
- **Historique** : toutes les parties enregistrées, filtre par mode.
- **Joueurs** : les joueurs croisés au moins 2 fois, ton bilan avec et contre eux, leur win rate.
- **Fiche joueur** : clic sur un joueur (en partie, dans un tableau des scores ou dans Joueurs) pour voir ses 20 dernières parties, ses agents et ses cartes. Jamais pour un joueur masqué.
- **Bilan de partie** : de retour dans les menus, une carte en bas à droite montre ton RR, ton K/D et ton ACS comparés à tes 20 parties précédentes dans le même mode. Elle ne prend pas la souris ni le clavier, se ferme seule après 20 s, et disparaît dès qu'une sélection d'agent commence. Invisible si Valorant est en plein écran exclusif (préférer « plein écran fenêtré »).
- **Alerte pause** : après deux défaites d'affilée (moins de 3 h entre les parties), la même carte rappelle ton win rate habituel dans ce cas.
- **Récap de session** : quand Valorant se ferme, une carte en bas à droite résume la session (victoires/défaites, RR, meilleure partie).
- **Réglages**, rangés par groupes : stats des autres joueurs, colonnes affichées dans Partie en cours, ouverture automatique avec Valorant, animation et onglet d'ouverture, taille et position de la fenêtre gardées, bilan de partie, alerte pause, récap de session, mises à jour. Le serveur est détecté automatiquement.

## Sources de données

| Source | Utilisée ? | Pourquoi |
|---|---|---|
| **API locale du client Riot** (jetons fournis par le client déjà connecté) | **Oui** | Aucun identifiant, aucune clé, toutes les données. Non documentée officiellement : peut casser à une mise à jour de Riot. |
| API officielle Riot | Non | Réservée aux applis approuvées par Riot. |
| tracker.gg | Non | Leur API demande une approbation et leurs conditions interdisent l'aspiration du site. Ce n'est de toute façon pas nécessaire : les mêmes données viennent de Riot. |
| Henrik Dev | Pas encore | Demande une clé, limité en requêtes. |
| valorant-api.com | Oui | Noms français et images des agents, cartes et rangs, gardés en cache et rafraîchis de temps en temps. |

Pas de lecture de la mémoire du jeu, rien n'est envoyé ailleurs : tout est dans `%APPDATA%\Looker`.

**Joueurs masqués** : un joueur en mode incognito reste « Joueur masqué » : Looker montre seulement son rang actuel et ses skins dans Partie en cours, jamais ses stats, son pic ni sa fiche. Couper « Stats des autres joueurs » dans Réglages retire aussi ce rang. L'historique Riot ne donne plus les pseudos des inconnus : seuls ceux de ton groupe (et ceux vus en partie avec leur pseudo visible) sont nommés.

## Légèreté

- Valorant fermé : un test de processus toutes les 15 s, zéro réseau, sauf une lecture de la boutique par jour si le Riot Client est ouvert.
- Valorant ouvert : lecture de la présence locale toutes les 5 s ; les serveurs Riot ne sont contactés qu'aux changements d'état. Le win rate et les agents des 10 joueurs se chargent en arrière-plan à la sélection d'agent (une partie déjà téléchargée sert pour tous ses joueurs, et tout est mis en cache 6 h).
- Boutique : une requête par jour. Battle pass : une à la connexion, puis une après chaque partie.
- Rounds, duels et positions des parties enregistrées avant la v2.9 (attaque / défense, clutchs et armes avant la v2.8) : complétées dans les menus, une toutes les 5 s et 60 au plus par lancement.
- Environ 60 Mo de RAM dans le Gestionnaire des tâches, fenêtre ouverte (mesuré le 01/01/2027) ; la mémoire est rendue au système après le démarrage et quand l'appli passe en arrière-plan.

## Stack

C# / WinForms sur .NET 10 (installateur en .NET Framework 4.8, déjà présent dans Windows), interface entièrement dessinée à la main (pas de navigateur embarqué).

Outil non officiel, non approuvé par Riot Games.
