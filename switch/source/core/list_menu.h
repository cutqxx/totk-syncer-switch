#ifndef TS_LIST_MENU_H
#define TS_LIST_MENU_H

#include <stddef.h>

#define LIST_MENU_VISIBLE 15 /* lines of items on one screen; longer lists scroll with the selection */

/* Text of a pick-one list screen: title, the visible window of items (the selected one marked with ">"), a line saying
   how many items are above or below the window, and the button hints. */
void list_menu_render(const char *title, const char *const *items, int count, int selected, char *out, size_t out_size);

#endif
