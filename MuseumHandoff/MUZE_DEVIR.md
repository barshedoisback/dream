# Tatlı Müze Projesi — Devir Notu (6 Kasım 2026)

Bu notu yeni sohbete yapıştır, `MuseumCute_Source.zip` dosyasını da ekle.

## Proje ne?
- Birinci şahıs, anomali bulma oyunu için **tatlı, low-poly, pastel bir fantastik müze** ortamı. Ticari değil, test projesi.
- Görsel hedef: pembe-mor-altın tonlar, cam gökyüzü kubbesi, tombul ve gülümseyen beyaz heykeller, kırmızı halı, sarmaşıklar, sıcak güneş ışığı. Referansın aynısı değil, aynı hissiyat.
- Eski karanlık/savaşçı versiyon bırakıldı ama silinmedi.
- **Şu anki öncelik: oynanış değil, asset ve ortam kalitesi.** Oyun sistemleri (rehber, ses, anomali mantığı) kaldırıldı; kullanıcı onay vermeden eklenmeyecek.

## Teknik ortam
- Unity **6000.6.3f1**, URP 17.6, sadece Input System, Linear renk, GPU Resident Drawer açık, Forward+.
- Unity projesi: `C:\Users\reall\dream`
- Blender 5.2. Müze Python (bpy) koduyla üretiliyor.

## Unity'de neler var?
| Ne | Yer |
|---|---|
| **Yeni tatlı müze sahnesi** | `Assets/Scenes/Museum_Cute.unity` |
| Eski karanlık sahne (dokunma) | `Assets/Scenes/Museum_V003.unity` |
| Müze modeli | `Assets/MuseumCute/MUSEUM_Cute_V004.fbx` |
| Dokular | `Assets/MuseumCute/Textures/` |
| Materyaller (otomatik üretilir) | `Assets/MuseumCute/Materials/` |
| Materyal ve ışık listeleri | `Assets/MuseumCute/layout_mats.txt`, `layout_lights.txt` |
| Sahne kurucu | `Assets/MuseumCute/Editor/MuseumCuteBuilder.cs` |
| Oyuncu kontrolü (WASD, fare, Shift) | `Assets/Museum/Runtime/MuseumPlayerController.cs` |

**Menüler:**
- `Museum > Cute > 1 Build Cute Museum`: Sahneyi FBX'ten sıfırdan kurar, materyalleri bağlar, çarpışmaları, ışıkları, post-processing'i ve yansıma problarını kurup kaydeder. Log: `Logs/MuseumCute.log`
- `Museum > Cute > 2 Capture Shots`: 12 sabit açıdan `Renders/Cute/shot_XX.png` görüntüleri alır.
- ⚠️ **`Museum > Build Playable Scene`'e asla basma.** Eski sahneyi sıfırlar.
- Eski sahneye ait menüler: Apply Art Pass ve Apply Look Pass.

## Müzenin düzeni (Unity koordinatları)
- **Yuvarlak salon (Rotunda):** Merkez (0,0,0), dış duvar yarıçapı 20 m, sütun halkası 16,5 m, balkon 7 m yükseklikte, kubbe tepesi yaklaşık 28 m. Ortada yıldız tutan melek heykeli, mor kaide ve ip bariyer var.
- Etrafta büstler, şans kedileri, tavşan, baykuş, vitrinler ve iki armiller küre var.
- **Merdivenler:** Kuzey kapısının iki yanından balkona çıkan iki kıvrımlı merdiven. Doğu tarafındaki yürüyerek test edildi.
- **Balkon:** Büstler, oyuncak ayı, penguen ve ördek heykelleri, teleskop, saksılar.
- **Dört galeri**, her biri 14 × 27 m, salonun dört yönünde:
  - **Krallık (Unity −Z):** Taçlı dev kedi, taht, şövalye, şato maketi, altın para vitrini, duvar saati, hazine sandığı, kristaller.
  - **Doğa:** Dinozor, asılı balina, çeşme, mantarlar, kelebek panoları.
  - **Gökyüzü:** Roket, asılı gezegenler, balonlar, gemi maketi, Ay küresi, teleskop.
  - **Giriş Lobisi (Unity +Z):** Bilet masası, hediye rafları, harita, afiş, ana kapılar, "Hoş Geldiniz" tabelası.
- Oyuncu başlangıcı: (0, 0.05, 15.5), yönü 180° (salona bakıyor).
- Yaklaşık 180 bin poligon ve 433 obje. 4K'da yaklaşık 144 FPS.

## Blender ve kod hattı (`MuseumCute_Source.zip` içinde)
- `Blender/make_textures.py`: Tüm özgün dokuları üretir: 12 tablo, zemin desenleri, sancaklar, Türkçe tabelalar, harita, afiş, plaket.
- `Blender/lib.py`: Low-poly modelleme yardımcıları (box, lathe, tube, sculpt, arch...).
- `Blender/statues.py`: Tüm sevimli heykeller ve objeler.
- `Blender/art.py`: Materyaller, salon mimarisi, galeriler, yerleşim ve ışık verisi.
- `Blender/build.py`: Çalıştırma dosyası. `python3 build.py --export` komutu FBX ve `exports/layout.json` üretir; `--render CAM_Spawn,...` önizleme render'ı alır.
- `Blender/layout_txt.py <proje> <çıktı>`: `layout.json` dosyasından Unity'nin okuduğu `layout_mats.txt` ve `layout_lights.txt` dosyalarını üretir.
- `Blender/Museum_V004.blend`: Düzenlenebilir Blender sahnesi.
- `Unity_Editor/MuseumCuteBuilder.cs`: Unity'deki kurucu betiğin kopyası.

**Güncelleme akışı:**
1. Python'u düzenle, `build.py --export` ve `layout_txt.py` çalıştır.
2. FBX, txt ve gerekirse dokuları `Assets/MuseumCute/` altına kopyala.
3. Unity'de Console'a tıkla, `Ctrl+R` ile yenile, yaklaşık 40 sn bekle.
4. `1 Build Cute Museum`, ardından `2 Capture Shots` çalıştır ve görüntüleri kontrol et.

## Adlandırma kuralları (önemli)
- Obje ön ekleri:
  - `Arch_`: Mesh çarpışması alır (duvar, zemin, merdiven).
  - `Prop_` ve `Rope_`: Kutu çarpışması alır.
  - `Deco_`: Çarpışması yok.
  - `Glass_`: Gölge düşürmez.
- Materyal adları `M_...` şeklindedir ve Unity'de isme göre eşlenir. **Ad değişirse materyal gri kalır.**
- FBX dışa aktarımı: Forward −Z, Up Y, FBX All scale, Smoothing Face.
- Blender X ekseni Unity'de −X'e, Blender Y ekseni Unity'de −Z'ye karşılık gelir.

## Bilinen eksikler ve sıradaki adımlar
1. Yuvarlak salonun zemini güneş alan yerlerde soluk, kubbedeki gökyüzü hafif puslu. Işık ve exposure ayarı gerekiyor.
2. Sarmaşıklar referanstaki kadar gür değil.
3. Plaketlerdeki yazılar temsilî; gerçek eser açıklamaları yazılabilir.
4. Batı merdiveni ve üç galerinin içi yürüyerek test edilmedi.
5. Kullanıcı kendi çizdiği tabloyu müzeye eklemek ve onu 3D'ye çevirip düzenletmek istiyor. `.glb` formatı tercih edilir.
6. İleride konuşulan oyun fikirleri, ancak kullanıcı onay verirse yapılacak:
   - Tatlı heykellerin yavaş yavaş bozulması (gözlerin açılması, başların dönmesi).
   - Fotoğraf makinesi ve müze kataloğu mekaniği.
   - Bozulan plaket metinleri.
   - Günden güne kararan müze.

## Kullanıcıyla çalışma şekli
- Türkçe, samimi konuş ("kanka"). Kod ve obje adları İngilizce olsun.
- **Onay almadan projeye özellik veya sistem ekleme.** Sorulan soruya önce cevap ver, sonra öner.
- Bilgisayarı kontrol etmeden önce haber ver. Ne yaptığını ve nedenini açıkla.
- Gri kutu veya placeholder kullanma, gerçek görünen assetler kullan.
- En iyi kaliteyi istiyor. Yapılmayan bir şeyi yapıldı diye söyleme; sonucu ekran görüntüsüyle göster.
- Kullanıcı Blender'da kendisi de değişiklik yapabilir. Yaparsa onun dosyasını temel al, kodla üstüne yazma.

## Teknik tuzaklar
- Unity'ye dosya gönderdikten sonra gerçekten yazıldığını boyutundan doğrula. Aynı adımda düzenleyip gönderince eski dosyanın gittiği oldu.
- Değişiklikten sonra Unity'yi yenilemeden menüyü çalıştırma.
- Uzun bekleme gerektiren işlemleri 50 saniyelik parçalara böl.
- NatureManufacture'ın eski FBX dosyalarını Blender açamıyor, Unity açabiliyor.
- Kullanıcının elindeki diğer asset paketleri:
  - `C:\Users\reall\maybeoneday\Assets\SimpleFantasyInteriors` (avize, perde, halı, vazo...)
  - NatureManufacture Castle and Dungeon
  - LeartesStudios
  - `Downloads\Barsedo_Toplama`
