# Postacie

Wybierz **Courier** w narzędziu **Player**, **NPC** lub **Monster**. Wciśnij **F5**, aby zobaczyć animację. **WASD** steruje chodem, a **lewy Shift** włącza bieg. W trybie edycji postać stoi w pozie spoczynkowej.

Gracz bez przypisanej grafiki (`Asset` równy `null`) korzysta z Courier. **Blue placeholder** zapisuje pusty ciąg znaków i przywraca niebieski znacznik. NPC i potwory zachowują własne znaczniki do czasu wybrania grafiki.

## Arkusz i szkielet

[Courier.png](Courier.png) ma przezroczyste tło i rozmiar 1536 × 1024 px. [Courier.rig.json](Courier.rig.json) przypisuje 15 fragmentów arkusza do kości. `Near` oznacza stronę bliżej kamery, a `Far` dalszą. Przy ruchu w lewo gra odbija całą pozę.

| Kość | Połączenie |
| --- | --- |
| `Torso` | Korpus obraca się wokół bioder. |
| `Neck`, `Head` | Szyja łączy korpus z głową. Obie kości mogą obracać się niezależnie. |
| `NearArm`, `NearForearm`, `NearHand` | Bark → łokieć → nadgarstek. Druga ręka ma przedrostek `Far`. |
| `NearThigh`, `NearShin`, `NearFoot` | Biodro → kolano → kostka. Druga noga ma przedrostek `Far`. |

Aby dodać postać, skopiuj oba pliki i nadaj im wspólną nazwę, np. `Scout.png` i `Scout.rig.json`. Zachowaj nazwy kości i ich rodziców (`Parent`). Współrzędne rosną w prawo i w dół.

| Pole | Sposób pomiaru |
| --- | --- |
| `Rect` | Lewy górny róg wycinka na oryginalnym arkuszu w pikselach, następnie szerokość i wysokość. |
| `Pivot` | Punkt obrotu w pikselach od lewego górnego rogu wycinka. |
| `Offset` | Położenie stawu względem punktu obrotu rodzica w jednostkach złożonej postaci. |
| `Scale` | Liczba jednostek postaci na piksel grafiki. |
| `Width`, `Height` | Wymiary złożonej postaci w spoczynku. Ich proporcje wyznaczają szerokość zaznaczenia i cienia. |

PNG bez pliku `.rig.json` działa jak pojedyncza statyczna grafika. Po zmianie plików uruchom ponownie aplikację. Z głównego katalogu repozytorium polecenie `dotnet run --project Runtime -- --character-gpu-test` zapisuje podgląd czterech póz Courier w `Runtime/obj/Courier-preview.png`.
