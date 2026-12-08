"""Extended Family Cover. Single field per QFieldMap('Extended Family Cover')."""
from dataclasses import dataclass
from typing import List
from products.base import Product, FieldSpec


@dataclass
class ExtendedFamilyCategory:
    """2026-09-09 (OpenItems #6): the old flat 'parents: bool' field and its FieldSpec were
    removed here. Confirmed dead on every path before removal: (1) BenefitPage routes any
    product in benefits.benefit_details.DETAIL_PRODUCTS — which includes "Extended Family
    Cover" — exclusively to DetailBenefitPage, so this FIELDS list was never rendered by any
    live page; (2) dataio/ctr_export.py's export loop explicitly skips DETAIL_PRODUCTS'
    flat fields, writing only via the _EXTFC_BD benefit_details mapping. The real, editable
    equivalent is ExtFCBenefit.ext_parents_selected (benefits/benefit_details.py), which the
    importer now populates directly on import — see tiles_to_allocations() in
    dataio/importer.py."""
    category_name: str = ""


FIELDS: List[FieldSpec] = []


class ExtendedFamily(Product):
    code = "Extended Family Cover"
    name = "Extended Family Cover"
    fields = FIELDS

    def new(self):
        return ExtendedFamilyCategory()

    def from_tile(self, tile):
        # 'parents' is deliberately not read here any more — the real destination for that
        # tile field is ExtFCBenefit.ext_parents_selected on quote.benefit_details, wired by
        # dataio/importer.py's _detail_from_tile() (OpenItems #6). This flat object no longer
        # has anywhere to put it.
        return ExtendedFamilyCategory(category_name=str(tile.get("category_name", "")))

    def validate_fields(self, c, i):
        return []


PRODUCT = ExtendedFamily()
