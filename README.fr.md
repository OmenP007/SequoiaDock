<div align="center">

![SequoiaDock — Native Liquid Glass Dock for Windows 11](assets/social-preview.jpg)

# SequoiaDock

**Un Dock macOS Liquid Glass natif, fluide et personnalisable pour Windows 11 — 215 Ko, zéro dépendance externe.**

[![Release](https://img.shields.io/github/v/release/OmenP007/SequoiaDock?style=flat-square&color=0A84FF)](https://github.com/OmenP007/SequoiaDock/releases/latest)
[![Size](https://img.shields.io/badge/taille-~215_Ko-34D399?style=flat-square)](https://github.com/OmenP007/SequoiaDock/releases/latest)
[![Platform](https://img.shields.io/badge/Windows_11-x64-0078D4?style=flat-square&logo=windows11&logoColor=white)](https://github.com/OmenP007/SequoiaDock)
[![Zero Dependencies](https://img.shields.io/badge/d%C3%A9pendances-0-A855F7?style=flat-square)](build.ps1)
[![License](https://img.shields.io/github/license/OmenP007/SequoiaDock?style=flat-square&color=64748B)](LICENSE)

[**English**](README.md) · **Français** · [**Télécharger v1.0.0**](https://github.com/OmenP007/SequoiaDock/releases/latest)

</div>

---

SequoiaDock transforme la barre des tâches Windows 11 en un **Dock flottant Liquid Glass** inspiré de macOS Sequoia et Sonoma, tout en conservant les **logos Windows 11 natifs** de vos applications, une intégration système complète et la **corbeille métallique macOS** dynamique.

<div align="center">

### Démo en direct

![Démo animée SequoiaDock — Effet loupe Liquid Glass, aperçus DWM 60 fps et Centre de contrôle](assets/demo.gif)

</div>

## Pourquoi SequoiaDock ?

| Fonctionnalité | **SequoiaDock** | Docks tiers classiques |
| :--- | :---: | :---: |
| **Gratuit & Open-Source (MIT)** | ✅ | ❌ / Freemium |
| **Poids de l'exécutable** | **~215 Ko** | 40–180 Mo |
| **Dépendances externes / Installeur** | **0 (portable)** | Installeur / services lourds |
| **Apple Liquid Glass (réfraction + reflet curseur)** | ✅ | ❌ |
| **Aperçus live DWM 60 fps (`DwmRegisterThumbnail`)** | ✅ | Limité |
| **Centre de contrôle intégré (Son, Luminosité, CPU/RAM)** | ✅ | ❌ |
| **Restauration garantie de la barre Windows (`--restore`)** | ✅ | Variable |

---

## Fonctionnalités principales

### Design Liquid Glass & Animations 60–144 Hz
- **4 matériaux optiques** : *Apple Liquid Glass* (réfraction convexe calée sur le fond d'écran + reflet spéculaire dynamique au curseur), *Sequoia Sombre*, *Sonoma Clair* et *Cristal Minimaliste*, plus flou **DWM Acrylic Windows 11** en option.
- **Taille ultra-modulable** : réglez la taille du Dock de **`22 px`** (ultra-compact) à **`68 px`** avec marges, espacements, séparateurs et indicateurs recalibrés proportionnellement.
- **Physique macOS authentique** : effet loupe sinusoïdal fluide au survol, rebond parabolique amorti à l'ouverture, et espace hors-pilule 100 % transparent aux clics.
- **Indicateurs d'état intelligents** : point lumineux sous les apps actives, pilule élargie sur l'app au premier plan, et point ambre discret lorsque toutes les fenêtres d'une application sont réduites.

### Gestion avancée des fenêtres & Productivité
- **Prévisualisation live 60 fps** : vignettes matérielles DWM (`DwmRegisterThumbnail`) au survol des apps ouvertes avec clic pour restaurer et clic milieu / `✕` pour fermer.
- **Glisser-déposer intelligent** :
  - Déposez un **fichier sur une application** du Dock pour l'ouvrir directement avec celle-ci.
  - Déposez des **fichiers sur la Corbeille macOS** pour les déplacer vers la Corbeille Windows (réversible).
  - Déposez un **`.exe`, `.lnk` ou dossier** sur le Dock pour l'épingler, ou réorganisez vos icônes épinglées à la souris (glisser vers le haut pour désépingler).
- **Piles de dossiers (Stacks)** : ouvrez *Téléchargements* et vos dossiers épinglés dans une fenêtre Liquid Glass avec bascule **Grille / Liste** (miniatures HD, taille et date).
- **Menus contextuels complets** : liste des fenêtres ouvertes, *Nouvelle fenêtre*, *Afficher toutes les fenêtres*, *Tout réduire*, *Garder / Retirer du Dock*, *Ouvrir au démarrage de Windows* et *Quitter*.

### Centre de contrôle Liquid Glass structuré (sans redondance)
- **En-tête** : horloge, date, jauge de batterie graphique et studio de personnalisation **Éditer** intégré.
- **Réseau & Média** : Wi-Fi, Bluetooth, Mode Avion, Partage mobile + contrôle multimédia en direct (`⏮` `⏯` `⏭`).
- **Affichage & Audio** : sliders capsules Apple pleine largeur pour la **Luminosité** (WMI asynchrone) et le **Son** (CoreAudio natif + clic icône pour Muet, ou molette directement sur le Dock).
- **Raccourcis Système (4×2 personnalisables)** : Mode Sombre Windows 11 en 1 clic, Éclairage nocturne, Focus, Diffuser (`Win+K`), Capture d'écran (`Win+Shift+S`), Bureaux virtuels (`Win+Tab`), Gestionnaire des tâches, Verrouiller, etc.
- **Moniteur Système** : suivi CPU % et RAM en temps réel.

---

## Raccourcis clavier & souris

| Action | Raccourci |
| :--- | :--- |
| Activer / désactiver le masquage automatique du Dock | `Win + Alt + D` |
| Afficher / masquer la barre des tâches Windows 11 native | `Win + Alt + T` |
| Ouvrir une nouvelle instance d'une application | `Clic milieu` sur son icône |
| Régler le volume Windows (+ OSD Liquid Glass) | `Molette` sur le Centre de contrôle / zone droite |
| Couper / réactiver le son | `Clic milieu` sur le Centre de contrôle |

---

## Téléchargement rapide (Windows 11 x64)

Téléchargez directement **`SequoiaDock.exe`** depuis la page des [**Releases GitHub**](https://github.com/OmenP007/SequoiaDock/releases/latest) et lancez-le — aucune installation requise.

## Compilation depuis les sources (Zéro SDK requis)

SequoiaDock se compile directement avec le compilateur **.NET Framework 4.8** intégré à Windows 11 (`csc.exe`) — aucun téléchargement Visual Studio ou .NET SDK nécessaire :

```powershell
git clone https://github.com/OmenP007/SequoiaDock.git
cd SequoiaDock
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

Pour restaurer la barre Windows 11 à tout moment :
- Clic droit sur le Dock → **Quitter SequoiaDock (Restaurer Windows)**, ou
- `Quitter et Restaurer Barre Windows.cmd`, ou
- `.\SequoiaDock.exe --restore`

---

## Licence

Distribué sous licence [MIT](LICENSE).
