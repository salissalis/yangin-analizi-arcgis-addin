# Yangın Analizi — ArcGIS Pro Add-in

Uydu görüntülerinden **dNBR (differenced Normalized Burn Ratio)** yöntemiyle yanmış alanı otomatik çıkaran bir ArcGIS Pro add-in'i. Yangın öncesi/sonrası çok bantlı uydu görüntülerini karşılaştırır, yanmış alan poligonunu üretir ve hektar cinsinden alanı raporlar.

## Özellikler

- **dNBR analizi**: NIR ve SWIR bantlarından NBR hesaplar, öncesi/sonrası farkını (dNBR) alıp eşik değeri üzerindeki hücreleri "yanmış" olarak işaretler.
- **Ad-tabanlı otomatik band algılama**: Sentinel-2, Landsat 8/9, Landsat 4/5/7, MODIS ve VIIRS için NIR/SWIR bantlarını görüntü içindeki **band adına** bakarak otomatik bulur — kullanıcının band numarasını elle bilmesi gerekmez. Ad okunamazsa kaynağın tipik pozisyonuna düşer ve kullanıcıyı uyarır; "Özel" kaynak seçilirse tamamen elle giriş yapılır.
- **Harita entegrasyonu**: Haritadaki raster katmanlarından seçim yapılabilir, ya da diskten doğrudan gözat ile raster seçilebilir.
- **Sonuç raporlama**: Çıktı poligon katmanı haritaya otomatik eklenir; toplam yanmış alan (hektar) panelde gösterilir.
- **Bilgi penceresi**: Panel üzerindeki "?" butonu, yöntemin nasıl çalıştığını ve her alanın ne işe yaradığını anlatan bir yardım penceresi açar.

## Gereksinimler

- ArcGIS Pro **3.6+**
- **Spatial Analyst** uzantı lisansı (Image Analyst bant erişimi için gerekli araçları içerir)
- .NET 8 (ArcGIS Pro SDK ile birlikte gelir)

## Kurulum

1. [Releases](../../releases) sayfasından en güncel `.esriAddinX` dosyasını indirin.
2. Dosyaya çift tıklayın; ArcGIS Pro add-in yükleyicisi otomatik açılır ve kurulumu tamamlar.
3. ArcGIS Pro'yu açın (veya zaten açıksa yeniden başlatın).

## Kullanım

1. Pro'da yangın öncesi ve sonrası (aynı bölgeyi kapsayan, hizalı) çok bantlı rasterları haritaya ekleyin.
2. **Yangın Analizi** sekmesi → **Yanmış Alanı Çıkar** butonuna tıklayın; panel açılır.
3. Görüntü kaynağını seçin (örn. Sentinel-2). "Bandları ada göre otomatik algıla" işaretliyse NIR/SWIR bantları otomatik bulunur.
4. Öncesi/sonrası rasterları seçin (harita katmanından veya Gözat ile diskten).
5. Gerekirse dNBR eşik değerini ayarlayın (varsayılan `0.10`).
6. Çıktı yolunu belirtin ve **Çalıştır**'a basın.
7. Sonuçta yanmış alan poligonu haritaya eklenir, panelde toplam hektar gösterilir.

Sonuç kaba/gürültülüyse eşiği yükseltin (örn. `0.27`); az yakalıyorsa düşürün.

## Kaynak koddan derleme

```bash
git clone https://github.com/salissalis/yangin-analizi-arcgis-addin.git
```

Visual Studio'da `Yangın.csproj` dosyasını açıp `Release` konfigürasyonuyla derleyin. ArcGIS Pro SDK for .NET yüklü olmalıdır (SDK'nın otomatik güncelleme ayarı kapalı tutulmalı; SDK 3.6 ↔ Pro 3.6 eşleşmesi korunmalı).

## Teknik yaklaşım

- C# add-in yalnızca arayüz (dockpane) + orkestrasyon + sonucu haritaya eklemeyi yapar.
- Analiz mantığı, add-in ile birlikte paketlenen bir **Python Toolbox** (`Toolboxes/FireExtraction.pyt`) içindedir; C#, bu aracı `Geoprocessing.ExecuteToolAsync` ile çağırır.

## Lisans

[MIT](LICENSE)
