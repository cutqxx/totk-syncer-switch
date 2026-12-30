#include <stdio.h>
#include <string.h>

#include "list_menu.h"
#include "test.h"

static void a_short_list_shows_every_item_and_marks_the_selection(void)
{
    const char *items[] = { "first", "second", "third" };
    char out[1024];

    list_menu_render("Pick one", items, 3, 1, out, sizeof out);

    CHECK_STR_EQ(out, "Pick one\n\n  first\n> second\n  third\n\nUp/Down - select    A - choose    B - cancel\n");
}

static void a_long_list_shows_a_window_around_the_selection_and_says_what_is_hidden(void)
{
    char names[40][16];
    const char *items[40];
    for (int i = 0; i < 40; i++) {
        snprintf(names[i], sizeof names[i], "item %02d", i);
        items[i] = names[i];
    }
    char out[4096];

    list_menu_render("Backups", items, 40, 20, out, sizeof out);

    CHECK(strstr(out, "  ... 13 more above\n") != NULL);
    CHECK(strstr(out, "  item 13\n") != NULL);
    CHECK(strstr(out, "> item 20\n") != NULL);
    CHECK(strstr(out, "  item 27\n") != NULL);
    CHECK(strstr(out, "item 12") == NULL);
    CHECK(strstr(out, "item 28") == NULL);
    CHECK(strstr(out, "  ... 12 more below\n") != NULL);
}

static void the_window_stays_full_at_both_ends(void)
{
    char names[40][16];
    const char *items[40];
    for (int i = 0; i < 40; i++) {
        snprintf(names[i], sizeof names[i], "item %02d", i);
        items[i] = names[i];
    }
    char out[4096];

    list_menu_render("Backups", items, 40, 0, out, sizeof out);
    CHECK(strstr(out, "more above") == NULL);
    CHECK(strstr(out, "  item 14\n") != NULL);
    CHECK(strstr(out, "  ... 25 more below\n") != NULL);

    list_menu_render("Backups", items, 40, 39, out, sizeof out);
    CHECK(strstr(out, "  ... 25 more above\n") != NULL);
    CHECK(strstr(out, "  item 25\n") != NULL);
    CHECK(strstr(out, "> item 39\n") != NULL);
    CHECK(strstr(out, "more below") == NULL);
}

void run_list_menu_tests(void)
{
    RUN_TEST(a_short_list_shows_every_item_and_marks_the_selection);
    RUN_TEST(a_long_list_shows_a_window_around_the_selection_and_says_what_is_hidden);
    RUN_TEST(the_window_stays_full_at_both_ends);
}
