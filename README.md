# SequoiaDock

**Un Dock macOS Liquid Glass natif, fluide et personnalisable pour Windows 11 — zéro dépendance externe.**

SequoiaDock transforme la barre des tâches Windows 11 en un Dock flottant inspiré de **macOS Sequoia / Sonoma & Apple Liquid Glass**, tout en conservant les **logos Windows 11 natifs** de vos applications, une intégration système complète et la **corbeille métallique macOS** dynamique.

---

## Fonctionnalités principales

### Design Liquid Glass & Animations 60–144 Hz
- **4 matériaux optiques** : *Apple Liquid Glass* (réfraction convexe calée sur le fond d'écran + reflet spéculaire dynamique qui suit le curseur), *Sequoia Sombre*, *Sonoma Clair* et *Cristal Minimaliste*, plus flou **DWM Acrylic Windows 11** en option.
- **Taille ultra-modulable** : réglez la taille du Dock de **`22 px`** (ultra-compact) à **`68 px`** avec marges, espacements, séparateurs et indicateurs recalibrés proportionnellement.
- **Physique macOS authentique** : effet loupe sinusoïdal fluide au survol, rebond parabolique amorti à l'ouverture, et espace hors-pilule 100 % transparent aux clics.
- **Indicateurs d'état intelligents** : point blanc lumineux sous les apps actives, pilule élargie sur l'app au premier plan, et point ambre discret lorsque toutes les fenêtres d'une application sont réduites.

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

Puis lancez :
- **Démarrer** : `SequoiaDock.exe` ou `Lancer SequoiaDock.cmd`
- **Restaurer la barre Windows 11 à tout moment** : clic droit sur le Dock → *Quitter SequoiaDock*, ou `Quitter et Restaurer Barre Windows.cmd`, ou en CLI :
  ```powershell
  .\SequoiaDock.exe --restore
  ```
- **Démarrage automatique avec Windows** : clic droit sur le Dock → *Ouvrir au démarrage de Windows* (ou exécutez `Activer ou Desactiver Demarrage Auto.ps1`).

---

## Architecture du projet

```text
SequoiaDock/
├── build.ps1                                 # Générateur d'icône + compilation .NET 4.8 (x64)
├── Lancer SequoiaDock.cmd                    # Lanceur rapide
├── Quitter et Restaurer Barre Windows.cmd    # Arrêt propre + restauration barre Windows
├── Activer ou Desactiver Demarrage Auto.ps1  # Toggle registre HKCU\...\Run
├── assets/
│   └── SequoiaDock.ico                       # Icône HD 256×256
└── src/
    ├── Program.cs                            # Point d'entrée, instance unique, DPI & filets de sécurité
    ├── DockWindow.cs                         # Moteur physique 60–144 Hz, rendu Liquid Glass & interactions
    ├── ControlCenterWindow.cs                # Centre de contrôle Liquid Glass Bento & studio Éditer
    ├── WindowPreviewPopup.cs                 # Aperçus live DWM Acrylic (DwmRegisterThumbnail)
    ├── LiquidOverlays.cs                     # Piles de dossiers (Grille/Liste) & OSD Volume flottant
    ├── FrostedPanels.cs                      # Menus contextuels & fenêtre Réglages du Dock
    ├── IconExtractor.cs                      # Extraction HD 256×256 (Win32/MSIX) & Corbeille macOS
    ├── WindowTracker.cs                      # Suivi fenêtres actives, UWP, plein écran & Corbeille
    ├── TaskbarController.cs                  # Contrôle barre Windows 11 & moteur de réfraction fond d'écran
    ├── SystemHardwareController.cs           # CoreAudio, luminosité WMI, réseau, CPU/RAM, thème Windows 11
    ├── VectorGlyphs.cs                       # Bibliothèque d'icônes vectorielles SF-style
    ├── DockConfig.cs                         # Configuration XML persistante (%LocalAppData%\SequoiaDock)
    ├── DockModels.cs                         # Modèles d'éléments & états d'animation
    └── NativeMethods.cs                      # P/Invoke Win32, DWM & Shell COM
```

## Licence

Distribué sous licence [MIT](LICENSE).
