# -*- coding: utf-8 -*-
import arcpy
from arcpy.sa import Float, Con


SOURCE_BANDS = {
    "Sentinel-2":    {"nir": ["B8", "B08", "B8A", "B08A"],
                      "swir": ["B12", "B012"],
                      "nir_default": 4,  "swir_default": 6},
    "Landsat 8/9":   {"nir": ["B5", "B05", "SR_B5", "BAND5", "BAND_5"],
                      "swir": ["B7", "B07", "SR_B7", "BAND7", "BAND_7"],
                      "nir_default": 5,  "swir_default": 7},
    "Landsat 4/5/7": {"nir": ["B4", "B04", "SR_B4", "BAND4", "BAND_4"],
                      "swir": ["B7", "B07", "SR_B7", "BAND7", "BAND_7"],
                      "nir_default": 4,  "swir_default": 6},
    "MODIS":         {"nir": ["B2", "B02", "SUR_REFL_B02", "BAND2", "BAND_2"],
                      "swir": ["B7", "B07", "SUR_REFL_B07", "BAND7", "BAND_7"],
                      "nir_default": 2,  "swir_default": 7},
    "VIIRS":         {"nir": ["M7", "M07", "I2", "I02"],
                      "swir": ["M11", "M_11"],
                      "nir_default": 7,  "swir_default": 11},
    "Ozel":          {"nir": [], "swir": [], "nir_default": None, "swir_default": None},
}


def _norm(s):
    return s.upper().replace("_", "").replace(" ", "").replace("-", "")


def get_band_names(raster):
    """(index, ad) listesi dondurur, 1-tabanli."""
    try:
        desc = arcpy.Describe(raster)
        return [(i, ch.name) for i, ch in enumerate(desc.children, start=1)]
    except Exception:
        return []


def resolve_band(raster, name_candidates):
    """Band ADINA gore 1-tabanli index bulur; bulamazsa None.
    TAM (normalize) eslesme kullanir -> B1'in B12 icinde yanlis eslesmesini onler."""
    if not name_candidates:
        return None
    cands = {_norm(c) for c in name_candidates}
    for idx, nm in get_band_names(raster):
        if _norm(nm) in cands:
            return idx
    return None


class Toolbox(object):
    def __init__(self):
        self.label = "Fire Extraction Toolbox"
        self.alias = "fireextraction"
        self.tools = [ExtractBurnedArea]


class ExtractBurnedArea(object):
    def __init__(self):
        self.label = "Extract Burned Area (dNBR)"
        self.description = ("Yangin oncesi/sonrasi cok bantli rasterlardan dNBR ile "
                            "yanmis alan poligonu uretir.")
        self.canRunInBackground = False

    def getParameterInfo(self):
        p_pre = arcpy.Parameter(displayName="Yangin oncesi raster", name="pre_raster",
                                datatype="GPRasterLayer", parameterType="Required",
                                direction="Input")
        p_post = arcpy.Parameter(displayName="Yangin sonrasi raster", name="post_raster",
                                 datatype="GPRasterLayer", parameterType="Required",
                                 direction="Input")
        p_src = arcpy.Parameter(displayName="Goruntu kaynagi", name="source",
                                datatype="GPString", parameterType="Required", direction="Input")
        p_src.filter.type = "ValueList"
        p_src.filter.list = list(SOURCE_BANDS.keys())
        p_src.value = "Sentinel-2"
        p_nir = arcpy.Parameter(displayName="NIR band numarasi", name="nir_band",
                                datatype="GPLong", parameterType="Required",
                                direction="Input")
        p_swir = arcpy.Parameter(displayName="SWIR band numarasi", name="swir_band",
                                 datatype="GPLong", parameterType="Required",
                                 direction="Input")
        p_auto = arcpy.Parameter(displayName="Bandlari ada gore otomatik algila", name="auto_detect",
                                 datatype="GPBoolean", parameterType="Optional", direction="Input")
        p_auto.value = True
        p_thr = arcpy.Parameter(displayName="dNBR esik degeri", name="threshold",
                                datatype="GPDouble", parameterType="Required",
                                direction="Input")
        p_thr.value = 0.10
        p_out = arcpy.Parameter(displayName="Cikti yanmis alan (poligon)", name="out_fc",
                                datatype="DEFeatureClass", parameterType="Required",
                                direction="Output")
        return [p_pre, p_post, p_src, p_nir, p_swir, p_auto, p_thr, p_out]

    def isLicensed(self):
        return arcpy.CheckExtension("Spatial") == "Available"

    def execute(self, parameters, messages):
        arcpy.CheckOutExtension("Spatial")
        arcpy.env.overwriteOutput = True

        pre = parameters[0].valueAsText
        post = parameters[1].valueAsText
        source = parameters[2].valueAsText
        nir = int(parameters[3].value)
        swir = int(parameters[4].value)
        auto = bool(parameters[5].value)
        thr = float(parameters[6].value)
        out_fc = parameters[7].valueAsText

        info = SOURCE_BANDS.get(source, SOURCE_BANDS["Ozel"])

        if auto and source != "Ozel":
            r_nir = resolve_band(post, info["nir"]) or resolve_band(pre, info["nir"])
            r_swir = resolve_band(post, info["swir"]) or resolve_band(pre, info["swir"])
            if r_nir and r_swir:
                messages.addMessage(
                    "Katman 1 (ad tabanli): NIR band '{}' -> #{}, SWIR band -> #{}".format(source, r_nir, r_swir))
                nir, swir = r_nir, r_swir
            else:
                messages.addWarningMessage(
                    "Band adlari okunamadi; Katman 2 (varsayilan pozisyon) kullaniliyor: "
                    "NIR=#{}, SWIR=#{}. Sonucu kontrol edin veya bandlari elle girin.".format(nir, swir))
        else:
            messages.addMessage("Otomatik algilama kapali; girilen bandlar kullaniliyor: NIR=#{}, SWIR=#{}".format(nir, swir))

        # Tani loglari + bant araligi guvenlik kontrolu: band numarasi dosyadaki bant sayisini
        # asarsa ExtractBand sessizce 0 sonuc uretebiliyor, bu yuzden erkenden acik hataya donusturuyoruz.
        for label, path in (("oncesi", pre), ("sonrasi", post)):
            desc = arcpy.Describe(path)
            messages.addMessage(
                "{}: bandCount={}, extent={}, spatialRef={}".format(
                    label, desc.bandCount, desc.extent, desc.spatialReference.name))
            if nir < 1 or nir > desc.bandCount or swir < 1 or swir > desc.bandCount:
                messages.addErrorMessage(
                    "{} rasterinde {} bant var; NIR={} veya SWIR={} bu aralik disinda. "
                    "Band numaralarini kontrol edin (katman sag tik > Properties > Source).".format(
                        label, desc.bandCount, nir, swir))
                raise arcpy.ExecuteError

        def nbr(raster, nir_i, swir_i):
            # Float() ONEMLI: tamsayi bolme hatasini onler
            nir_b = Float(arcpy.ia.ExtractBand(raster, band_ids=[nir_i]))
            swir_b = Float(arcpy.ia.ExtractBand(raster, band_ids=[swir_i]))
            return (nir_b - swir_b) / (nir_b + swir_b)

        messages.addMessage("NBR (oncesi) hesaplaniyor...")
        nbr_pre = nbr(pre, nir, swir)
        messages.addMessage("NBR (sonrasi) hesaplaniyor...")
        nbr_post = nbr(post, nir, swir)

        messages.addMessage("dNBR hesaplaniyor...")
        dnbr = nbr_pre - nbr_post

        dnbr_tmp = arcpy.CreateScratchName("dnbr", "", "RasterDataset", arcpy.env.scratchGDB)
        dnbr.save(dnbr_tmp)
        dnbr_min = arcpy.management.GetRasterProperties(dnbr_tmp, "MINIMUM").getOutput(0)
        dnbr_max = arcpy.management.GetRasterProperties(dnbr_tmp, "MAXIMUM").getOutput(0)
        dnbr_mean = arcpy.management.GetRasterProperties(dnbr_tmp, "MEAN").getOutput(0)
        messages.addMessage(
            "dNBR istatistik -> min={}, max={}, mean={}".format(dnbr_min, dnbr_max, dnbr_mean))

        messages.addMessage("Esik uygulaniyor (yanmis = 1)...")
        burned = Con(arcpy.Raster(dnbr_tmp) >= thr, 1)  # esigin ustu = 1, alti = NoData

        tmp = arcpy.CreateScratchName("burn", "", "RasterDataset", arcpy.env.scratchGDB)
        burned.save(tmp)

        messages.addMessage("Raster -> Poligon...")
        arcpy.conversion.RasterToPolygon(tmp, out_fc, "NO_SIMPLIFY", "Value")

        messages.addMessage("Alan (hektar) hesaplaniyor...")
        arcpy.management.AddField(out_fc, "Area_ha", "DOUBLE")
        arcpy.management.CalculateGeometryAttributes(
            out_fc, [["Area_ha", "AREA_GEODESIC"]], area_unit="HECTARES")

        arcpy.CheckInExtension("Spatial")
        messages.addMessage("Bitti: " + out_fc)
