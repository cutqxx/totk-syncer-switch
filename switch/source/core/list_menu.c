#include "list_menu.h"

#include <stdio.h>
#include <string.h>

#include "text.h"

static void append(char *out, size_t out_size, const char *format, const char *a, const char *b)
{
    size_t used = strlen(out);
    if (used < out_size) {
        snprintf(out + used, out_size - used, format, a, b);
    }
}

static void append_count(char *out, size_t out_size, const char *format, int value)
{
    size_t used = strlen(out);
    if (used < out_size) {
        snprintf(out + used, out_size - used, format, value);
    }
}

/* The first visible item: the window follows the selection and never shows empty lines at the end. */
static int window_start(int count, int selected)
{
    if (count <= LIST_MENU_VISIBLE) {
        return 0;
    }
    int start = selected - LIST_MENU_VISIBLE / 2;
    if (start < 0) {
        start = 0;
    }
    if (start > count - LIST_MENU_VISIBLE) {
        start = count - LIST_MENU_VISIBLE;
    }
    return start;
}

void list_menu_render(const char *title, const char *const *items, int count, int selected, char *out, size_t out_size)
{
    int start = window_start(count, selected);
    int end = start + LIST_MENU_VISIBLE < count ? start + LIST_MENU_VISIBLE : count;
    snprintf(out, out_size, "%s\n\n", title);
    if (start > 0) {
        append_count(out, out_size, TXT_LIST_MORE_ABOVE "\n", start);
    }
    for (int i = start; i < end; i++) {
        append(out, out_size, "%s %s\n", i == selected ? ">" : " ", items[i]);
    }
    if (end < count) {
        append_count(out, out_size, TXT_LIST_MORE_BELOW "\n", count - end);
    }
    append(out, out_size, "\n%s%s\n", TXT_ACCOUNT_MENU_BUTTONS, "");
}
