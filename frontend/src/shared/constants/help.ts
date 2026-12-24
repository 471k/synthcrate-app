/**
 * The static user manual (`public/user-manual/index.html`), served outside the SPA: link to it with a plain `<a>`,
 * never a router `<Link>`. The public footer and the public header's account menu use it (D48 DA5).
 */
export const USER_MANUAL_HREF = "/user-manual/index.html";

/** The manual's section on the five parts and their lines (PD156): the key above a list of tracks links here. */
export const FIVE_PARTS_HELP_HREF = `${USER_MANUAL_HREF}#listener-ai-labels`;
