#ifndef TS_SAVE_APPLY_H
#define TS_SAVE_APPLY_H

#include <stddef.h>

#include "config.h"
#include "ports.h"
#include "save_validate.h"
#include "sd_backup.h"
#include "zip_reader.h"

/* The one safe path that writes a ZIP into the Switch save: "Get from PC" and the restore of an SD backup. */
typedef enum {
    APPLY_OK,                /* written; message is empty, the caller words the success */
    APPLY_GAME_RUNNING,      /* before any change */
    APPLY_GAME_CHECK_FAILED, /* before any change */
    APPLY_DOES_NOT_FIT,      /* bigger than the Switch save; before any change */
    APPLY_BACKUP_FAILED,     /* the safety SD backup could not be made or verified; before any change */
    APPLY_MOUNT_FAILED,      /* the read-write mount failed; nothing changed */
    APPLY_WRITE_FAILED,      /* writing failed before anything changed */
    APPLY_RESTORED_BACKUP,   /* writing failed after a change; A put the safety backup back */
    APPLY_LEFT_INCOMPLETE,   /* writing failed after a change; B left the save as it was */
    APPLY_RESTORE_FAILED     /* writing failed, and putting the safety backup back failed too */
} apply_kind_t;

typedef struct {
    const account_t *account;
    zip_reader_t *reader;              /* already checked with save_validate_zip */
    const save_zip_stats_t *stats;
    sd_backup_reason_t safety_reason;  /* the reason of the SD backup made of the current save */
    const char *what;                  /* "the PC save", "the backup": named in the screen texts */
} apply_request_t;

/* Called after the user said yes. Order: check the game -> compare with the Switch save size -> SD backup of the current
   save (verified) -> check the game again -> HOME locked -> read-write mount -> write with commits -> unmount -> HOME
   unlocked. Nothing is written before the backup is verified. When writing fails after something changed, the user
   chooses between restoring that backup (the same write path) and leaving the save as is. The save is unmounted on
   every path. backup_out names the safety backup once it exists (empty otherwise); message holds the user text unless
   APPLY_OK. */
apply_kind_t save_apply_zip(const sync_env_t *env, const config_t *cfg, const apply_request_t *request,
                            char backup_out[SD_BACKUP_NAME_SIZE], char *message, size_t message_size);

#endif
