import { useEffect, useState } from "react";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/app/components/ui/card";
import { Input } from "@/app/components/ui/input";
import { Label } from "@/app/components/ui/label";
import { Textarea } from "@/app/components/ui/textarea";
import { Button } from "@/app/components/ui/button";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "@/app/components/ui/table";
import { Badge } from "@/app/components/ui/badge";
import { Switch } from "@/app/components/ui/switch";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/app/components/ui/dialog";
import { websiteContentApi, type RentalCityDto } from "@/app/services/websiteContentApi";
import { useQueryClient } from "@tanstack/react-query";
import { MapPin, Plus, Pencil, Trash2, ArrowUp, ArrowDown, Eye, EyeOff } from "lucide-react";
import { toast } from "sonner";
import { PageContentGate } from "@/app/components/shared/PageLoader";

function slugify(value: string): string {
  return value
    .trim()
    .toLowerCase()
    .replace(/[^a-z0-9]+/g, "-")
    .replace(/^-+|-+$/g, "")
    .slice(0, 80);
}

function errorMessage(err: unknown, fallback: string): string {
  return err instanceof Error && err.message ? err.message : fallback;
}

export function RentalCitiesManager() {
  const queryClient = useQueryClient();
  const [loading, setLoading] = useState(true);
  const [schemaReady, setSchemaReady] = useState(true);
  const [enabled, setEnabled] = useState(true);
  const [cities, setCities] = useState<RentalCityDto[]>([]);
  const [savingToggle, setSavingToggle] = useState(false);
  const [dialogOpen, setDialogOpen] = useState(false);
  const [editing, setEditing] = useState<RentalCityDto | null>(null);
  const [name, setName] = useState("");
  const [slug, setSlug] = useState("");
  const [slugTouched, setSlugTouched] = useState(false);
  const [note, setNote] = useState("");
  const [isPublished, setIsPublished] = useState(true);
  const [saving, setSaving] = useState(false);

  const refreshPublic = async () => {
    await queryClient.invalidateQueries({ queryKey: ["publicWebsiteContent"] });
  };

  const load = async () => {
    setLoading(true);
    try {
      const full = await websiteContentApi.getAdminContent();
      if (!full || full.rentalCities == null) {
        setSchemaReady(false);
        return;
      }
      setSchemaReady(true);
      setEnabled(full.settings?.showRentalCities !== false);
      setCities([...full.rentalCities].sort((a, b) => a.sortOrder - b.sortOrder));
    } catch (err) {
      toast.error(errorMessage(err, "Could not load rental cities."));
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    void load();
  }, []);

  const handleToggle = async (next: boolean) => {
    setSavingToggle(true);
    setEnabled(next);
    try {
      await websiteContentApi.setRentalCitiesEnabled(next);
      await refreshPublic();
      toast.success(next ? "City rental pages are on." : "City rental pages are off.");
    } catch (err) {
      setEnabled(!next);
      toast.error(errorMessage(err, "Could not update the city pages switch."));
    } finally {
      setSavingToggle(false);
    }
  };

  const openAdd = () => {
    setEditing(null);
    setName("");
    setSlug("");
    setSlugTouched(false);
    setNote("");
    setIsPublished(true);
    setDialogOpen(true);
  };

  const openEdit = (city: RentalCityDto) => {
    setEditing(city);
    setName(city.name);
    setSlug(city.slug);
    setSlugTouched(true);
    setNote(city.note);
    setIsPublished(city.isPublished);
    setDialogOpen(true);
  };

  const handleSave = async () => {
    if (!name.trim() || !note.trim()) {
      toast.error("Enter the city name and a short local note.");
      return;
    }
    setSaving(true);
    try {
      await websiteContentApi.upsertRentalCity({
        id: editing?.id,
        name: name.trim(),
        slug: slugify(slug || name),
        note: note.trim(),
        sortOrder: editing?.sortOrder ?? 0,
        isPublished,
      });
      setDialogOpen(false);
      await load();
      await refreshPublic();
      toast.success(editing ? "City updated." : "City added.");
    } catch (err) {
      toast.error(errorMessage(err, "Could not save this city."));
    } finally {
      setSaving(false);
    }
  };

  const handleDelete = async (city: RentalCityDto) => {
    if (!city.id) return;
    if (!window.confirm(`Remove ${city.name} from the rental pages?`)) return;
    try {
      await websiteContentApi.deleteRentalCity(city.id);
      await load();
      await refreshPublic();
      toast.success(`${city.name} removed.`);
    } catch (err) {
      toast.error(errorMessage(err, "Could not remove this city."));
    }
  };

  const handleMove = async (city: RentalCityDto, direction: -1 | 1) => {
    if (!city.id) return;
    try {
      await websiteContentApi.moveRentalCity(city.id, direction);
      await load();
      await refreshPublic();
    } catch (err) {
      toast.error(errorMessage(err, "Could not reorder cities."));
    }
  };

  const handlePublish = async (city: RentalCityDto, next: boolean) => {
    try {
      await websiteContentApi.upsertRentalCity({ ...city, isPublished: next });
      await load();
      await refreshPublic();
    } catch (err) {
      toast.error(errorMessage(err, "Could not update this city."));
    }
  };

  return (
    <PageContentGate loading={loading}>
      <div className="space-y-6">
        {!schemaReady ? (
          <Card>
            <CardHeader>
              <CardTitle className="text-lg">Rental cities are not ready</CardTitle>
              <CardDescription>
                Restart the API so it can create the city pages storage, then reload this screen.
              </CardDescription>
            </CardHeader>
          </Card>
        ) : (
          <>
            <Card>
              <CardHeader>
                <CardTitle className="text-lg flex items-center gap-2">
                  <MapPin className="h-5 w-5 text-primary" /> City rental pages
                </CardTitle>
                <CardDescription>
                  These pages are public SEO pages for equipment on rent. Equipment cards stay the same on every city. Titles are built from the city name.
                </CardDescription>
              </CardHeader>
              <CardContent>
                <div className="flex flex-col gap-4 rounded-lg border bg-card p-4 sm:flex-row sm:items-center sm:justify-between">
                  <div className="space-y-1">
                    <div className="flex items-center gap-2">
                      <Label htmlFor="rental-cities-enabled" className="text-base font-semibold">
                        Publish city rental pages
                      </Label>
                      {enabled ? (
                        <Badge variant="outline" className="gap-1 border-emerald-200 bg-emerald-50 text-emerald-700">
                          <Eye className="h-3.5 w-3.5" /> On
                        </Badge>
                      ) : (
                        <Badge variant="outline" className="gap-1">
                          <EyeOff className="h-3.5 w-3.5" /> Off
                        </Badge>
                      )}
                    </div>
                    <p className="text-sm text-muted-foreground">
                      {enabled
                        ? "Published cities appear on /rent, in the footer, and in the sitemap."
                        : "The /rent pages, footer links, and sitemap entries are hidden."}
                    </p>
                  </div>
                  <Switch
                    id="rental-cities-enabled"
                    checked={enabled}
                    disabled={savingToggle}
                    onCheckedChange={(value) => void handleToggle(value)}
                  />
                </div>
              </CardContent>
            </Card>

            <Card>
              <CardHeader className="flex flex-col gap-3 sm:flex-row sm:items-center sm:justify-between">
                <div>
                  <CardTitle className="text-lg">Cities</CardTitle>
                  <CardDescription>Add, hide, edit, or reorder the cities visitors can open.</CardDescription>
                </div>
                <Button onClick={openAdd}>
                  <Plus className="mr-2 h-4 w-4" /> Add city
                </Button>
              </CardHeader>
              <CardContent>
                {cities.length === 0 ? (
                  <p className="text-sm text-muted-foreground">No cities yet. Add one to publish a rental page.</p>
                ) : (
                  <Table>
                    <TableHeader>
                      <TableRow>
                        <TableHead className="w-16">Order</TableHead>
                        <TableHead>City</TableHead>
                        <TableHead>Address</TableHead>
                        <TableHead>Note</TableHead>
                        <TableHead>Visible</TableHead>
                        <TableHead className="text-right">Actions</TableHead>
                      </TableRow>
                    </TableHeader>
                    <TableBody>
                      {cities.map((city, index) => (
                        <TableRow key={city.id ?? city.slug}>
                          <TableCell>{index + 1}</TableCell>
                          <TableCell className="font-medium">{city.name}</TableCell>
                          <TableCell className="text-muted-foreground">/rent/{city.slug}</TableCell>
                          <TableCell className="max-w-[280px] truncate">{city.note}</TableCell>
                          <TableCell>
                            <Switch
                              checked={city.isPublished}
                              onCheckedChange={(value) => void handlePublish(city, value)}
                              aria-label={`Show ${city.name}`}
                            />
                          </TableCell>
                          <TableCell className="text-right">
                            <div className="flex justify-end gap-1">
                              <Button
                                variant="ghost"
                                size="icon"
                                disabled={index === 0}
                                onClick={() => void handleMove(city, -1)}
                                aria-label={`Move ${city.name} up`}
                              >
                                <ArrowUp className="h-4 w-4" />
                              </Button>
                              <Button
                                variant="ghost"
                                size="icon"
                                disabled={index === cities.length - 1}
                                onClick={() => void handleMove(city, 1)}
                                aria-label={`Move ${city.name} down`}
                              >
                                <ArrowDown className="h-4 w-4" />
                              </Button>
                              <Button variant="ghost" size="icon" onClick={() => openEdit(city)} aria-label={`Edit ${city.name}`}>
                                <Pencil className="h-4 w-4" />
                              </Button>
                              <Button variant="ghost" size="icon" onClick={() => void handleDelete(city)} aria-label={`Remove ${city.name}`}>
                                <Trash2 className="h-4 w-4" />
                              </Button>
                            </div>
                          </TableCell>
                        </TableRow>
                      ))}
                    </TableBody>
                  </Table>
                )}
              </CardContent>
            </Card>
          </>
        )}

        <Dialog open={dialogOpen} onOpenChange={setDialogOpen}>
          <DialogContent>
            <DialogHeader>
              <DialogTitle>{editing ? "Edit city" : "Add city"}</DialogTitle>
              <DialogDescription>
                The page title and description are generated from the city name. The note is the local line at the top of the page.
              </DialogDescription>
            </DialogHeader>
            <div className="space-y-4">
              <div className="space-y-2">
                <Label htmlFor="rental-city-name">City name</Label>
                <Input
                  id="rental-city-name"
                  value={name}
                  maxLength={80}
                  onChange={(event) => {
                    const next = event.target.value;
                    setName(next);
                    if (!slugTouched) setSlug(slugify(next));
                  }}
                />
              </div>
              <div className="space-y-2">
                <Label htmlFor="rental-city-slug">Page address</Label>
                <Input
                  id="rental-city-slug"
                  value={slug}
                  maxLength={80}
                  onChange={(event) => {
                    setSlugTouched(true);
                    setSlug(slugify(event.target.value));
                  }}
                />
                <p className="text-xs text-muted-foreground">Visitors open /rent/{slug || "city-name"}.</p>
              </div>
              <div className="space-y-2">
                <Label htmlFor="rental-city-note">Local note</Label>
                <Textarea
                  id="rental-city-note"
                  value={note}
                  maxLength={500}
                  rows={3}
                  onChange={(event) => setNote(event.target.value)}
                />
              </div>
              <div className="flex items-center justify-between rounded-lg border p-3">
                <Label htmlFor="rental-city-published">Show this city</Label>
                <Switch id="rental-city-published" checked={isPublished} onCheckedChange={setIsPublished} />
              </div>
            </div>
            <DialogFooter>
              <Button variant="outline" onClick={() => setDialogOpen(false)}>Cancel</Button>
              <Button onClick={() => void handleSave()} disabled={saving}>
                {saving ? "Saving..." : "Save city"}
              </Button>
            </DialogFooter>
          </DialogContent>
        </Dialog>
      </div>
    </PageContentGate>
  );
}
