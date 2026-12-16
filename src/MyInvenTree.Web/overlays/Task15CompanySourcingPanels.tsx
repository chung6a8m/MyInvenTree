import { Stack, Title } from '@mantine/core';
import { useQuery } from '@tanstack/react-query';
import { useApi } from '../../contexts/ApiContext';
import { ManufacturerPartTable } from '../../tables/purchasing/ManufacturerPartTable';
import { SupplierPartTable } from '../../tables/purchasing/SupplierPartTable';

/** Company sourcing sections are gated by the server's actual collection OPTIONS contract. */
export default function Task15CompanySourcingPanels({
  companyId,
  isManufacturer,
  isSupplier
}: {
  companyId: number;
  isManufacturer: boolean;
  isSupplier: boolean;
}) {
  const api = useApi();
  const manufacturerOptions = useQuery({
    queryKey: ['task15', 'manufacturerpart', 'options'],
    queryFn: () => api.options('/api/company/part/manufacturer/'),
    retry: false,
    enabled: isManufacturer
  });
  const supplierOptions = useQuery({
    queryKey: ['task15', 'supplierpart', 'options'],
    queryFn: () => api.options('/api/company/part/'),
    retry: false,
    enabled: isSupplier
  });

  return (
    <Stack gap="md">
      {isManufacturer && manufacturerOptions.data?.actions?.GET && (
        <Stack gap="xs">
          <Title order={3}>Manufacturer Parts</Title>
          <ManufacturerPartTable manufacturerId={companyId} />
        </Stack>
      )}
      {isSupplier && supplierOptions.data?.actions?.GET && (
        <Stack gap="xs">
          <Title order={3}>Supplier Parts</Title>
          <SupplierPartTable supplierId={companyId} />
        </Stack>
      )}
    </Stack>
  );
}
