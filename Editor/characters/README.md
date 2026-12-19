# Courier i wymienne części postaci

## Jak zmienić wygląd

1. W edytorze wybierz **Player**, **NPC** lub **Monster**, a następnie **Courier**. Żeby zmienić istniejącego NPC, kliknij jego nazwę na liście. Dla istniejącego potwora użyj **Sprite** w jego właściwościach.
2. Strzałkami pod nazwą **Courier** zmieniaj części niezależnie. **Head** wybiera głowę, **Outfit** zmienia strój, a **Helmet** zakłada lub zdejmuje hełm. **None** oznacza odkrytą głowę.
3. Zapisz mapę i wciśnij **F5**. Przytrzymaj **lewy Shift**, żeby biec. Po zatrzymaniu postać zachowuje ostatni kierunek. W trybie edycji stoi w pozie podstawowej.

| Klawisze | Widok postaci |
| --- | --- |
| **S** | Prosto od przodu, twarzą do kamery. |
| **S + A**, **S + D**, **A**, **D** | Od przodu pod kątem w lewo lub w prawo. |
| **W** | Prosto od tyłu. |
| **W + A**, **W + D** | Od tyłu pod kątem w lewo lub w prawo. |

Dwie głowy, dwa stroje i opcjonalny hełm dają **osiem kombinacji**. Strój i hełm zmieniają wyłącznie wygląd. Nie dodają obrony i nie zajmują miejsca w ekwipunku.

## Co jest na każdym arkuszu

[Courier.rig.json](Courier.rig.json) łączy 15 ruchomych części. [Courier.png](Courier.png) ma 768 × 432 px. Wspólne kończyny są narysowane raz, a silnik obraca je wokół stawów. Każda para w dwóch pierwszych rzędach ma najpierw część bliższą kamerze (`Near`), potem dalszą (`Far`).

![Arkusz kończyn i szyi](Courier.png)

| Rząd | Od lewej do prawej | Rola w ruchu |
| --- | --- | --- |
| 1 | Dwa ramiona z rękawami (`Arm`), dwa przedramiona (`Forearm`), dwie dłonie (`Hand`) | Łańcuch od barku przez łokieć do nadgarstka. |
| 2 | Dwa uda (`Thigh`), dwie golenie (`Shin`), dwa buty (`Foot`) | Łańcuch od biodra przez kolano do kostki. |
| 3 | Szyja (`Neck`), pięta (`Back`), uniesiony but (`Raised`), but widziany z tyłu pod kątem (`RearQuarter`), but z przodu (`Front`) i jego uniesiony wariant (`FrontRaised`) | Szyja łączy głowę z tułowiem. Obie nogi korzystają ze wspólnych wycinków dla widoków od tyłu i prosto od przodu. |

### Głowy

Od lewej widać głowę z przodu pod kątem, prosto od tyłu, od tyłu pod kątem i prosto od przodu. Przy ruchu w lewo silnik odbija całą pozę. Głowa porusza się razem z szyją.

| [Brown.png](parts/Brown.png) · brązowe włosy | [Blond.png](parts/Blond.png) · jasne włosy |
| --- | --- |
| ![Brązowa głowa w czterech ujęciach](parts/Brown.png) | ![Jasna głowa w czterech ujęciach](parts/Blond.png) |

### Stroje i hełm

**[Tunic.png](parts/Tunic.png)** zawiera podstawową tunikę z szalikiem. Od lewej są przód pod kątem, plecy, plecy pod kątem i przód na wprost.

![Tunika](parts/Tunic.png)

**[Leather.png](parts/Leather.png)** zawiera cztery ujęcia skórzanej zbroi w tej samej kolejności co tunika. Dwa ostatnie wycinki to hełm podstawowy i hełm do ruchu po skosie w głąb ekranu. Zbroja zastępuje tunikę na kości `Torso`. Hełm jest dodatkową warstwą na kości `Head`, więc podąża za głową. Można nosić go również z tuniką.

![Skórzana zbroja i hełm](parts/Leather.png)

## Jak dodać nową część

1. Skopiuj arkusz o właściwym układzie, np. `parts/Blond.png` jako `parts/Red.png`. Zachowaj przezroczystość, rozmiar, położenie stawów i wszystkie widoki. Pliki w `parts/` nie pojawiają się w palecie jako samodzielne postacie.
2. W [Courier.rig.json](Courier.rig.json) w obiekcie o nazwie `Head` zmień listę na `"Sheets": ["Brown.png", "Blond.png", "Red.png"]`. Dla stroju edytuj `Torso.Sheets`, a dla hełmu `Helmet.Sheets`. Jeżeli plik ma i strój, i hełm, umieść go na obu listach. Nazwy plików są liczone od katalogu `Editor/characters/parts/`.
3. Uruchom ponownie edytor lub grę. Sprawdź nowy wariant w postoju, ruchu w lewo oraz w biegu do kamery i od niej.

| Element | Podstawowy [x, y, szerokość, wysokość] | Od tyłu | Od tyłu pod kątem | Prosto od przodu |
| --- | --- | --- | --- | --- |
| Głowa | `[2, 2, 186, 171]` | `[194, 2, 184, 170]` | `[386, 2, 184, 170]` | `[578, 2, 184, 170]` |
| Tułów | `[4, 4, 142, 193]` | `[156, 4, 142, 193]` | `[308, 4, 142, 193]` | `[460, 4, 142, 193]` |
| Hełm | `[612, 4, 200, 192]` | Jak podstawowy | `[812, 4, 200, 192]` | Jak podstawowy |

### Pola szkieletu

| Pole | Znaczenie |
| --- | --- |
| `Name`, `Parent` | Nazwa kości i jej rodzic. Tułów jest korzeniem. Obrót rodzica porusza też jego dziećmi. |
| `Sheets` | Warianty grafiki. Pierwsza głowa i pierwszy strój są domyślne. Bez tego pola kość czyta główny PNG. |
| `Rect` | Wycinek w pikselach od lewego górnego rogu arkusza. X rośnie w prawo, Y w dół. |
| `Pivot` | Punkt obrotu w pikselach od lewego górnego rogu wycinka. |
| `Offset` | Położenie stawu względem stawu rodzica w jednostkach złożonej postaci. |
| `Scale` | Liczba jednostek postaci na piksel grafiki. |
| `Front` | Widok na wprost podczas ruchu w stronę kamery. Bez `Head.Front` silnik zachowuje podstawowe ujęcie pod kątem. Hełm korzysta z podstawowego wycinka z osobnym punktem obrotu. |
| `FrontRaised` | Uniesiony but podczas kroku w stronę kamery. |
| `Back` | Wycinek, punkt obrotu i skala dla widoku od tyłu. `Head.Back` włącza ten widok. Pozostałe kości bez `Back` używają podstawowego wycinka. |
| `RearQuarter` | Widok z tyłu pod kątem. Włącza go `Head.RearQuarter`. Jeśli głowa nie ma tego widoku, silnik używa `Back` lub podstawowej pozy. Przy skręcie w lewo odbija wszystkie warstwy razem. |
| `Raised` | Widok podeszwy uniesionej stopy w chodzie i biegu od tyłu. |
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

W głównym katalogu repozytorium polecenie `dotnet run --project Runtime -- --character-test` sprawdza m.in. stawy, kierunek ruchu i zapis wariantów. Polecenie `dotnet run --project Runtime -- --character-gpu-test` zapisuje dziesięć póz do `Runtime/obj/Courier-preview.png`.

[Prompty użyte do przygotowania nowych grafik](GENERATION.md)
