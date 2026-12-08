"""Characterize the quote and category lifecycle used by the migration."""
import os
import sys

import _support

from core.app_state import SchemeState
from core.categories import CategorySet
from core.constants import MAX_CATEGORIES, MAX_QUOTES


def test_quote_selection_deletion_and_limit_behavior():
    state = SchemeState()

    assert len(state.quotes) == 1
    assert state.active_quote().name == "Quote 1"
    assert state.active == 0

    while state.can_add_quote():
        state.add_quote()

    assert len(state.quotes) == MAX_QUOTES
    active = state.active_quote()
    assert state.add_quote() is active
    assert len(state.quotes) == MAX_QUOTES

    state.set_active(2)
    selected = state.active_quote()
    state.set_active(-1)
    assert state.active_quote() is selected
    state.set_active(MAX_QUOTES)
    assert state.active_quote() is selected

    state.remove_quote(2)
    assert len(state.quotes) == MAX_QUOTES - 1
    assert state.active == 2
    assert state.active_quote().name == "Quote 4"
    state.remove_quote(-1)
    assert len(state.quotes) == MAX_QUOTES - 1


def test_category_count_clamps_and_blank_add_uses_count_based_name():
    state = SchemeState()

    state.set_category_count(-1)
    assert state.categories.count == 0

    state.set_category_count(MAX_CATEGORIES + 1)
    assert state.categories.count == MAX_CATEGORIES
    assert state.categories.items[0].name == "Category 1"
    assert state.categories.items[-1].name == f"Category {MAX_CATEGORIES}"

    state.set_category_count(0)
    category = state.add_category("")
    assert category is not None
    assert category.code == 1000
    assert category.name == "Category 1"


def test_category_codes_reuse_lowest_free_slot_and_preserve_order():
    categories = CategorySet.of("First", "Second", "Third")

    categories.remove(1001)
    added = categories.add("Fourth")

    assert added is not None
    assert (added.code, added.name) == (1001, "Fourth")
    assert [(item.code, item.name) for item in categories.items] == [
        (1000, "First"),
        (1002, "Third"),
        (1001, "Fourth"),
    ]

    categories.rename(1002, "")
    categories.rename(9999, "Missing")
    assert [(item.code, item.name) for item in categories.items] == [
        (1000, "First"),
        (1002, ""),
        (1001, "Fourth"),
    ]


def test_category_removal_cleans_every_quote_but_preserves_python_scope_state():
    state = SchemeState()
    state.categories = CategorySet.of("First", "Second")
    first = state.active_quote()
    second = state.add_quote()

    first.set_allocated("GLA", 1000, True)
    first.set_allocated("GLA", 1001, True)
    second.set_allocated("GLA", 1000, True)
    for quote in (first, second):
        quote.locked.setdefault("GLA", set()).update({1000, 1001})
        quote.benefit_details.setdefault("GLA", {})[1000] = object()
        quote.benefit_details.setdefault("GLA", {})[1001] = object()

    first_second_category_benefit = first.benefit("GLA", 1001)
    state.remove_category(1000)

    assert state.categories.codes() == [1001]
    assert first.allocation["GLA"] == {1001}
    assert second.allocation["GLA"] == set()
    assert first.locked["GLA"] == {1001}
    assert second.locked["GLA"] == {1001}
    assert 1000 not in first.benefits["GLA"]
    assert first.benefits["GLA"][1001] is first_second_category_benefit
    assert first.benefit_details["GLA"] == {1001: first.benefit_details["GLA"][1001]}
    assert 1000 not in second.benefit_details["GLA"]
    assert first.selection.is_on("GLA")
    assert second.selection.is_on("GLA")


def test_removing_missing_category_still_cleans_orphaned_quote_data():
    state = SchemeState()
    quote = state.active_quote()
    quote.set_allocated("GLA", 1019, True)
    quote.locked.setdefault("GLA", set()).add(1019)

    state.remove_category(1019)

    assert state.categories.count == 0
    assert quote.allocation["GLA"] == set()
    assert quote.locked["GLA"] == set()
    assert quote.selection.is_on("GLA")


def test_new_and_duplicated_quotes_copy_only_their_python_defined_state():
    state = SchemeState()
    source = state.active_quote()
    source.scheme.scheme_name = "Source scheme"
    source.set_allocated("GLA", 1000, True)

    added = state.add_quote()
    assert added.name == "Quote 2"
    assert added.scheme.scheme_name == "Source scheme"
    assert added.allocation == {}
    assert added.members is not source.members

    duplicate = state.duplicate_active()
    assert duplicate.name == "Quote 3"
    assert duplicate.scheme.scheme_name == "Source scheme"
    assert duplicate.allocation == {}

    state.set_active(0)
    source.set_allocated("GLA", 1000, True)
    duplicate = state.duplicate_active()
    assert duplicate.allocation == {"GLA": {1000}}
    duplicate.set_allocated("GLA", 1000, False)
    assert source.allocation["GLA"] == {1000}
