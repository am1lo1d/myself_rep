#pragma once

// SE3D version.
//
// The user decides the version for each patch. Format: SE3D.<major><minor>lc<patch>
// Example: SE3D.01lc2 is the first language-change patch of release 0.1.

#define SE3D_VERSION_MAJOR 0
#define SE3D_VERSION_MINOR 1
#define SE3D_VERSION_PATCH 2

// Human-readable version shown in the UI and launcher.
// Format: SE3D.<global>lc<n>[e<m>][v<k>]
#define SE3D_VERSION_STRING "SE3D.01lc2e6"

// Marketing release tag (0.1, 0.2, ...). Kept separate from the patch label.
#define SE3D_VERSION_RELEASE "0.1"
#define SE3D_VERSION_STAGE "M4"
