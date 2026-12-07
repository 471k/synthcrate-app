import { useLocation } from "react-router-dom";

/** Shows the current query string, so a test can see the link's token leave the URL. */
export function LocationProbe() {
  const location = useLocation();
  return <p data-testid="location">{location.pathname + location.search}</p>;
}
