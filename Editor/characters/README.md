# Courier i wymienne części postaci

## Jak zmienić wygląd

1. W edytorze wybierz **Player**, **NPC** lub **Monster**, a następnie **Courier**. Żeby zmienić istniejącego NPC, kliknij jego nazwę na liście. Dla istniejącego potwora użyj **Sprite** w jego właściwościach.
2. Strzałkami pod nazwą **Courier** zmieniaj części niezależnie. **Head** wybiera głowę, **Outfit** zmienia strój, a **Helmet** zakłada lub zdejmuje hełm. **None** oznacza odkrytą głowę.
3. Zapisz mapę i wciśnij **F5**. Przytrzymaj **lewy Shift**, żeby biec. Po zatrzymaniu postać zachowuje ostatni kierunek. W trybie edycji stoi w pozie podstawowej.

| Klawisze | Widok postaci |
| --- | --- |
| **S** | Od przodu pod kątem, z zachowaniem ostatniej strony. |
| **S + A**, **S + D**, **A**, **D** | Od przodu pod kątem w lewo lub w prawo. |
| **W** | Od tyłu pod kątem, z zachowaniem ostatniej strony. |
| **W + A**, **W + D** | Od tyłu pod kątem w lewo lub w prawo. |

Dwie głowy, dwa stroje i opcjonalny hełm dają **osiem kombinacji**. Strój i hełm zmieniają wyłącznie wygląd. Nie dodają obrony i nie zajmują miejsca w ekwipunku.

## Z czego składa się skórzana zbroja

Wybierz **Outfit → Leather**, żeby założyć napierśnik razem z szalem, pasem i dołem tuniki. Hełm zakładasz osobno przez **Helmet → Leather**. Podpisy po lewej wskazują części wspólne dla obu strojów. Na dole planszy widać cztery wycinki w takiej kolejności jak w [Leather.png](parts/Leather.png).

![Courier w zbroi. Po lewej rękaw, karwasz, rękawica, spodnie, nagolennik i but. Po prawej hełm, szal, napierśnik, pas z klamrą i dół tuniki.](parts/podglad/Courier-zbroja.png)

## Co jest na każdym arkuszu

[Courier.rig.json](Courier.rig.json) łączy 15 ruchomych części. [Courier.png](Courier.png) ma 768 × 432 px. Wspólne kończyny są narysowane raz, a silnik obraca je wokół stawów. W podstawowej pozie każda para w dwóch pierwszych rzędach ma najpierw część bliższą kamerze (`Near`), potem dalszą (`Far`).

![Arkusz kończyn i szyi](Courier.png)

| Rząd | Od lewej do prawej | Rola w ruchu |
| --- | --- | --- |
| 1 | Dwa ramiona z rękawami (`Arm`), dwa przedramiona (`Forearm`), dwie dłonie (`Hand`) | Łańcuch od barku przez łokieć do nadgarstka. |
| 2 | Dwa uda (`Thigh`), dwie golenie (`Shin`), dwa buty (`Foot`) | Łańcuch od biodra przez kolano do kostki. |
| 3 | Szyja (`Neck`) i but widziany od tyłu pod kątem (`RearQuarter`) | Szyja łączy głowę z tułowiem. W tylnym ujęciu obie nogi używają tego samego wycinka buta. |

### Głowy

Po lewej jest głowa widziana od przodu pod kątem, po prawej od tyłu pod kątem. Przy ruchu w lewo silnik odbija całą pozę. Głowa porusza się razem z szyją.

| [Brown.png](parts/Brown.png) · brązowe włosy | [Blond.png](parts/Blond.png) · jasne włosy |
| --- | --- |
| ![Brązowa głowa w dwóch ujęciach](parts/Brown.png) | ![Jasna głowa w dwóch ujęciach](parts/Blond.png) |

### Stroje i hełm

**[Tunic.png](parts/Tunic.png)** zawiera podstawową tunikę z szalikiem. Po lewej jest przód pod kątem, po prawej plecy pod kątem.

![Tunika](parts/Tunic.png)

**[Leather.png](parts/Leather.png)** zawiera dwa ujęcia skórzanej zbroi w tej samej kolejności co tunika. Dwa ostatnie wycinki to hełm podstawowy i hełm do ruchu po skosie w głąb ekranu. Zbroja zastępuje tunikę na kości `Torso`. Hełm jest dodatkową warstwą na kości `Head`, więc podąża za głową. Można nosić go również z tuniką.

![Skórzana zbroja i hełm](parts/Leather.png)

## Jak dodać nową część

1. Skopiuj arkusz o właściwym układzie, np. `parts/Blond.png` jako `parts/Red.png`. Zachowaj przezroczystość, rozmiar, położenie stawów i oba widoki. Pliki w `parts/` nie pojawiają się w palecie jako samodzielne postacie.
2. W [Courier.rig.json](Courier.rig.json) w obiekcie o nazwie `Head` zmień listę na `"Sheets": ["Brown.png", "Blond.png", "Red.png"]`. Dla stroju edytuj `Torso.Sheets`, a dla hełmu `Helmet.Sheets`. Jeżeli plik ma i strój, i hełm, umieść go na obu listach. Nazwy plików są liczone od katalogu `Editor/characters/parts/`.
3. Uruchom ponownie edytor lub grę. Sprawdź nowy wariant w postoju, ruchu w lewo oraz w biegu do kamery i od niej.

| Element | Od przodu pod kątem [x, y, szerokość, wysokość] | Od tyłu pod kątem |
| --- | --- | --- |
| Głowa | `[2, 2, 186, 171]` | `[194, 2, 184, 170]` |
| Tułów | `[4, 4, 142, 193]` | `[156, 4, 142, 193]` |
| Hełm | `[308, 4, 200, 192]` | `[508, 4, 200, 192]` |

### Pola szkieletu

| Pole | Znaczenie |
| --- | --- |
| `Name`, `Parent` | Nazwa kości i jej rodzic. Tułów jest korzeniem. Obrót rodzica porusza też jego dziećmi. |
| `Sheets` | Warianty grafiki. Pierwsza głowa i pierwszy strój są domyślne. Bez tego pola kość czyta główny PNG. |
| `Rect` | Wycinek w pikselach od lewego górnego rogu arkusza. X rośnie w prawo, Y w dół. |
| `Pivot` | Punkt obrotu w pikselach od lewego górnego rogu wycinka. |
| `Offset` | Położenie stawu względem stawu rodzica w jednostkach złożonej postaci. |
| `Scale` | Liczba jednostek postaci na piksel grafiki. |
| `RearQuarter` | Ujęcie od tyłu pod kątem. Włącza je `Head.RearQuarter`. Kości bez tego pola używają podstawowego wycinka. |
| `Width`, `Height` | Wymiary złożonej postaci. Proporcje wpływają na zaznaczenie i cień. |

### Zapis mapy

Każdy gracz, NPC i potwór ma własne pole `Look`. Przykładowy fragment danych gracza w jasnych włosach, zbroi i bez hełmu wygląda tak.

```json
{
  "Asset": "characters/Courier.png",
  "Look": { "Head": "Blond.png", "Outfit": "Leather.png", "Helmet": null }
}
```

Brak `Look` oznacza podstawową głowę i tunikę bez hełmu. U gracza `Asset` równy `null` wybiera Courier, a pusty tekst oznacza **Blue placeholder**. NPC i potwory bez grafiki zachowują swoje znaczniki.

PNG bez pliku `.rig.json` poza katalogiem `parts/` działa jak pojedyncza statyczna grafika. Starsze szkielety z jednym arkuszem działają bez dopisywania nowych pól.

## Sprawdzenie

W głównym katalogu repozytorium polecenie `dotnet run --project Runtime -- --character-test` sprawdza m.in. stawy, kierunek ruchu i zapis wariantów. Polecenie `dotnet run --project Runtime -- --character-gpu-test` zapisuje sześć póz do `Runtime/obj/Courier-preview.png`.

[Prompty użyte do przygotowania nowych grafik](GENERATION.md)
